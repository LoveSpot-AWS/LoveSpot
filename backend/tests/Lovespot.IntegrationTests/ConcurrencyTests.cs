using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Các ca gọi đồng thời của ghép đôi, Couple, lượt AI Member: kết quả phải như khi gọi lần lượt.</summary>
[Collection(ApiCollection.Name)]
public sealed class ConcurrencyTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static readonly object Area = new { minLat = 10.69, maxLat = 10.71, minLng = 106.69, maxLng = 106.71 };

    private static Task<int> MatchNotifications(Who who) =>
        ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'match'", ("u", who.Id));

    /// <summary>BR-MAT-03: hai người thích nhau cùng lúc: đúng một match, mỗi người một thông báo match. Lặp nhiều cặp để lộ race.</summary>
    [Fact]
    public async Task BR_MAT_03_mutual_like_at_same_time_creates_one_match()
    {
        for (var i = 0; i < 5; i++)
        {
            var a = await _api.Member($"cc-match-{i}-a");
            var b = await _api.Member($"cc-match-{i}-b", female: true);

            var r = await Task.WhenAll(
                _api.Post("/api/matching/swipes", a.Token, new { toUserId = b.Id, action = "like" }),
                _api.Post("/api/matching/swipes", b.Token, new { toUserId = a.Id, action = "like" }));

            Assert.All(r, x => x.Ok());
            Assert.Equal(1, r.Count(x => x["matched"].GetBoolean()));
            Assert.Equal(1, await ApiClient.Count(
                "select count(*) from matches where (user1_id=@a and user2_id=@b) or (user1_id=@b and user2_id=@a)", ("a", a.Id), ("b", b.Id)));
            Assert.Equal((1, 1), (await MatchNotifications(a), await MatchNotifications(b)));
        }
    }

    /// <summary>BR-MAT-02: một người quẹt một người nhiều lần cùng lúc: một lượt quẹt, phần còn lại MAT_ALREADY_SWIPED.</summary>
    [Fact]
    public async Task BR_MAT_02_concurrent_swipes_on_same_person_store_one_swipe()
    {
        var a = await _api.Member("cc-swipe-a");
        var b = await _api.Member("cc-swipe-b", female: true);

        var r = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            _api.Post("/api/matching/swipes", a.Token, new { toUserId = b.Id, action = "like" })));

        Assert.Equal(1, r.Count(x => x.Status == 200));
        Assert.All(r.Where(x => x.Status != 200), x => x.FailsWith("MAT_ALREADY_SWIPED"));
        Assert.Equal(1, await ApiClient.Count("select count(*) from swipes where from_user_id=@a and to_user_id=@b", ("a", a.Id), ("b", b.Id)));
    }

    /// <summary>BR-MAT-13: hai người mời Couple nhau cùng lúc: chỉ một lời mời đang chờ, lần còn lại MAT_COUPLE_INVITE_PENDING.</summary>
    [Fact]
    public async Task BR_MAT_13_concurrent_invites_between_pair_leave_one_pending()
    {
        for (var i = 0; i < 3; i++)
        {
            var (a, b, _) = await _api.Matched($"cc-inv-{i}");

            var r = await Task.WhenAll(
                _api.Post("/api/couples/invitations", a.Token, new { userId = b.Id }),
                _api.Post("/api/couples/invitations", b.Token, new { userId = a.Id }),
                _api.Post("/api/couples/invitations", a.Token, new { userId = b.Id }));

            Assert.Equal(1, r.Count(x => x.Status == 200));
            Assert.All(r.Where(x => x.Status != 200), x => x.FailsWith("MAT_COUPLE_INVITE_PENDING"));
            Assert.Equal(1, await ApiClient.Count(
                "select count(*) from couples where status = 'pending' and ((user1_id=@a and user2_id=@b) or (user1_id=@b and user2_id=@a))",
                ("a", a.Id), ("b", b.Id)));
        }
    }

    /// <summary>
    /// BR-MAT-12: X nhận lời mời của B và C, chấp nhận cả hai cùng lúc: đúng một Couple active, lần còn lại bị từ chối
    /// (MAT_ALREADY_IN_COUPLE hoặc lời mời đã hết hiệu lực); Couple active không có end_reason, lời mời còn lại cancelled vì superseded.
    /// </summary>
    [Fact]
    public async Task BR_MAT_12_accepting_two_invitations_at_same_time_forms_one_couple()
    {
        for (var i = 0; i < 5; i++)
        {
            var x = await _api.Member($"cc-acc-{i}-x", female: true);
            var b = await _api.Member($"cc-acc-{i}-b");
            var c = await _api.Member($"cc-acc-{i}-c");
            var invites = new List<string>();
            foreach (var p in new[] { b, c })
            {
                (await _api.Post("/api/matching/swipes", p.Token, new { toUserId = x.Id, action = "like" })).Ok();
                (await _api.Post("/api/matching/swipes", x.Token, new { toUserId = p.Id, action = "like" })).Ok();
                invites.Add((await _api.Post("/api/couples/invitations", p.Token, new { userId = x.Id })).Ok().Id);
            }

            var r = await Task.WhenAll(invites.Select(id => _api.Post($"/api/couples/invitations/{id}/accept", x.Token)));

            var states = string.Join(", ", await Task.WhenAll(invites.Select(id =>
                ApiFixture.ScalarAsync<string>("select status || '/' || coalesce(end_reason, '-') from couples where id = @id", ("id", Guid.Parse(id))))));
            Assert.True(r.Count(y => y.Status == 200) == 1, $"Lần {i}: {string.Join(", ", r.Select(y => $"{y.Status} {y.Code}"))}; lời mời: {states}");
            Assert.All(r.Where(y => y.Status != 200), y =>
                Assert.True(y.Code is "MAT_ALREADY_IN_COUPLE" or "MAT_COUPLE_INVITE_NOT_PENDING", $"{y.Status} {y.Code}: {y.Body}"));
            Assert.Equal(1, await ApiClient.Count(
                "select count(*) from couples where status = 'active' and (user1_id=@x or user2_id=@x)", ("x", x.Id)));
            Assert.Equal(0, await ApiClient.Count(
                "select count(*) from couples where status = 'pending' and (user1_id=@x or user2_id=@x)", ("x", x.Id)));
            var won = invites[Array.FindIndex(r, y => y.Status == 200)];
            var lost = invites.Single(id => id != won);
            Assert.Equal("active/-", await ApiFixture.ScalarAsync<string>(
                "select status || '/' || coalesce(end_reason, '-') from couples where id = @id", ("id", Guid.Parse(won))));
            Assert.Equal("cancelled/superseded", await ApiFixture.ScalarAsync<string>(
                "select status || '/' || coalesce(end_reason, '-') from couples where id = @id", ("id", Guid.Parse(lost))));
        }
    }

    /// <summary>
    /// BR-MAT-12: lời mời mới gửi đúng lúc lời mời khác của cùng người đang được chấp nhận (D mời X, X mời E trong lúc X chấp nhận
    /// B): sau cùng X có Couple active và không còn lời mời pending nào của X; lời mời mới hoặc bị từ chối MAT_ALREADY_IN_COUPLE,
    /// hoặc tạo trước rồi hết hiệu lực (superseded).
    /// </summary>
    [Fact]
    public async Task BR_MAT_12_invite_sent_while_another_is_accepted_leaves_no_pending()
    {
        for (var i = 0; i < 5; i++)
        {
            var x = await _api.Member($"cc-inv-acc-{i}-x", female: true);
            var b = await _api.Member($"cc-inv-acc-{i}-b");
            var d = await _api.Member($"cc-inv-acc-{i}-d");
            var e = await _api.Member($"cc-inv-acc-{i}-e");
            foreach (var p in new[] { b, d, e })
            {
                (await _api.Post("/api/matching/swipes", p.Token, new { toUserId = x.Id, action = "like" })).Ok();
                (await _api.Post("/api/matching/swipes", x.Token, new { toUserId = p.Id, action = "like" })).Ok();
            }

            var invite = (await _api.Post("/api/couples/invitations", b.Token, new { userId = x.Id })).Ok().Id;

            var r = await Task.WhenAll(
                _api.Post($"/api/couples/invitations/{invite}/accept", x.Token),
                _api.Post("/api/couples/invitations", d.Token, new { userId = x.Id }),
                _api.Post("/api/couples/invitations", x.Token, new { userId = e.Id }));

            r[0].Ok();
            Assert.All(r[1..].Where(y => y.Status != 200), y => y.FailsWith("MAT_ALREADY_IN_COUPLE"));
            Assert.Equal(1, await ApiClient.Count(
                "select count(*) from couples where status = 'active' and (user1_id=@x or user2_id=@x)", ("x", x.Id)));
            var pending = await ApiClient.Count(
                "select count(*) from couples where status = 'pending' and (user1_id=@x or user2_id=@x)", ("x", x.Id));
            Assert.True(pending == 0, $"Lần {i}: còn {pending} lời mời pending; kết quả {string.Join(", ", r.Select(y => $"{y.Status} {y.Code}"))}");
            foreach (var created in r[1..].Where(y => y.Status == 200))
            {
                Assert.Equal("cancelled/superseded", await ApiFixture.ScalarAsync<string>(
                    "select status || '/' || coalesce(end_reason, '-') from couples where id = @id", ("id", Guid.Parse(created.Id))));
            }
        }
    }

    /// <summary>
    /// BR-AI-02: Member gọi AI đồng thời nhiều hơn giới hạn tốc độ mỗi phút: khóa theo người dùng giữ đúng giới hạn, đúng số lần có
    /// kết quả, phần còn lại 429 AI_RATE_LIMITED và không được lưu.
    /// </summary>
    [Fact]
    public async Task BR_AI_02_concurrent_member_calls_stop_at_rate_limit()
    {
        var m = await _api.Member("cc-ai");
        await _api.Place(m, "Quán cc-ai");
        var limit = await ApiFixture.ScalarAsync<int>(
            "select (value #>> '{}')::int from system_settings where key = 'ai.rate_limit_per_minute'");
        Assert.True(limit > 0, "Cần đặt ai.rate_limit_per_minute.");

        var r = await Task.WhenAll(Enumerable.Range(0, limit + 3).Select(_ =>
            _api.Post("/api/ai/place-suggestions", m.Token, new { area = Area })));

        Assert.Equal(limit, r.Count(x => x.Status == 200));
        Assert.All(r.Where(x => x.Status != 200), x => x.Fails(429, "AI_RATE_LIMITED"));
        Assert.Equal(limit, await ApiClient.Count(
            "select count(*) from ai_requests where user_id = @u and response is not null", ("u", m.Id)));
    }
}
