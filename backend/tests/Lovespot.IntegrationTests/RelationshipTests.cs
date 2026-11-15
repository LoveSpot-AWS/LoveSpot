using System.Text.Json;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Ghép đôi, Couple, kết nối, follow, chặn, tìm người (UC-MAT).</summary>
[Collection(ApiCollection.Name)]
public sealed class RelationshipTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<int> Notifications(Who who, string type) =>
        ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = @t", ("u", who.Id), ("t", type));

    private static Task<string?> MatchStatus(Guid matchId) =>
        ApiFixture.ScalarAsync<string>("select status from matches where id = @id", ("id", matchId));

    private static Task<string?> CoupleStatus(Guid coupleId) =>
        ApiFixture.ScalarAsync<string>("select status from couples where id = @id", ("id", coupleId));

    private static Task<int> Follows(Who from, Who to) => ApiClient.Count(
        "select count(*) from follows where follower_id = @a and following_user_id = @b", ("a", from.Id), ("b", to.Id));

    private static bool HasUser(Res page, Who who) => page["items"].EnumerateArray().Any(i => IdOf(i) == who.Id);

    private static Guid IdOf(JsonElement item) =>
        Guid.Parse((item.TryGetProperty("user", out var u) ? u : item).GetProperty("id").GetString()!);

    private async Task<string> Connected(Who a, Who b)
    {
        var id = (await _api.Post("/api/connections", a.Token, new { userId = b.Id })).Ok().Id;
        (await _api.Post($"/api/connections/{id}/accept", b.Token)).Ok();
        return id;
    }

    // ---------- Ghép đôi ----------

    /// <summary>BR-MAT-01: khớp giới tính hai chiều. Người tìm Nữ mà người kia không tìm Nam thì không hiện và không quẹt được.</summary>
    [Fact]
    public async Task BR_MAT_01_suggestions_require_two_way_gender_match()
    {
        var (_, g2) = await _api.Genders();
        var a = await _api.Member("mat01-a");
        var b = await _api.Member("mat01-b", female: true);
        var c = await _api.Member("mat01-c", female: true);
        (await _api.Patch("/api/me/profile", c.Token, new { seekingGenderIds = new[] { g2 } })).Ok();

        var suggestions = (await _api.Get("/api/matching/suggestions", a.Token)).Ok().Body.EnumerateArray().Select(IdOf).ToList();
        Assert.DoesNotContain(c.Id, suggestions);
        (await _api.Post("/api/matching/swipes", a.Token, new { toUserId = c.Id, action = "like" })).FailsWith("MAT_NOT_COMPATIBLE");
        (await _api.Post("/api/matching/swipes", a.Token, new { toUserId = b.Id, action = "like" })).Ok();
    }

    /// <summary>BR-MAT-26: chỉ Member active; xếp theo số sở thích chung giảm dần. BR-MAT-06: người đang có Couple vẫn hiện.</summary>
    [Fact]
    public async Task BR_MAT_26_BR_MAT_06_suggestions_active_members_by_shared_interests_couples_included()
    {
        var tags = (await _api.Get("/api/interests")).Ok().Body.EnumerateArray().Select(t => t.GetProperty("id").GetInt32()).Take(3).ToArray();
        var me = await _api.Member("mat26-me", interestIds: tags);
        var two = await _api.Member("mat26-two", female: true, interestIds: tags[..2]);
        var three = await _api.Member("mat26-three", female: true, interestIds: tags);
        var off = await _api.Member("mat26-off", female: true, interestIds: tags);
        (await _api.Post("/api/me/deactivate", off.Token, new { cancelUpcomingBookings = false })).Ok();
        var (_, inCouple, _) = await _api.Couple("mat26-cp");
        (await _api.Patch("/api/me/profile", inCouple.Token, new { interestTagIds = tags })).Ok();

        var ids = (await _api.Get("/api/matching/suggestions", me.Token)).Ok().Body.EnumerateArray().Select(IdOf).ToList();

        Assert.DoesNotContain(off.Id, ids);
        Assert.Contains(inCouple.Id, ids);
        Assert.True(ids.IndexOf(three.Id) < ids.IndexOf(two.Id), "Người chung 3 sở thích phải đứng trước người chung 2.");
    }

    /// <summary>BR-MAT-18, BR-MAT-19, BR-MAT-20: hủy match không báo người kia; lời mời Couple đang chờ tự hủy; không match lại được.</summary>
    [Fact]
    public async Task BR_MAT_18_BR_MAT_19_BR_MAT_20_unmatch_cancels_pending_invite_and_cannot_rematch()
    {
        var (a, b, matchId) = await _api.Matched("mat18");
        var conn = await Connected(a, b);
        var invite = Guid.Parse((await _api.Post("/api/couples/invitations", a.Token, new { userId = b.Id })).Ok().Id);
        var before = await ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", b.Id));

        Assert.Equal(204, (await _api.Delete($"/api/matches/{matchId}", a.Token)).Status);

        Assert.Equal("unmatched", await MatchStatus(matchId));
        Assert.Equal("cancelled", await CoupleStatus(invite));
        Assert.Equal(before, await ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", b.Id)));
        Assert.False(HasUser((await _api.Get("/api/matches", b.Token)).Ok(), a));
        Assert.Equal("accepted", await ApiFixture.ScalarAsync<string>("select status from connections where id = @id", ("id", Guid.Parse(conn))));
        Assert.Equal((1, 1), (await Follows(a, b), await Follows(b, a)));
        (await _api.Post("/api/matching/swipes", a.Token, new { toUserId = b.Id, action = "like" })).FailsWith("MAT_ALREADY_SWIPED");
        (await _api.Post("/api/couples/invitations", a.Token, new { userId = b.Id })).FailsWith("MAT_COUPLE_NOT_ELIGIBLE");
    }

    /// <summary>BR-MAT-19: hủy match khi đang là Couple thì Couple kết thúc, người kia nhận thông báo như BR-MAT-14.</summary>
    [Fact]
    public async Task BR_MAT_19_unmatch_while_couple_ends_couple_and_notifies()
    {
        var (a, b, coupleId) = await _api.Couple("mat19");
        var matchId = await ApiFixture.ScalarAsync<Guid>(
            "select id from matches where (user1_id=@a and user2_id=@b) or (user1_id=@b and user2_id=@a)", ("a", a.Id), ("b", b.Id));

        Assert.Equal(204, (await _api.Delete($"/api/matches/{matchId}", a.Token)).Status);

        Assert.Equal("ended", await CoupleStatus(coupleId));
        Assert.Equal(1, await Notifications(b, "couple_ended"));
    }

    // ---------- Couple ----------

    /// <summary>BR-MAT-04: chỉ mời người đang match; Couple hình thành khi người nhận chấp nhận. BR-MAT-12: đang có Couple thì không mời được.</summary>
    [Fact]
    public async Task BR_MAT_04_BR_MAT_12_invite_requires_match_and_no_active_couple()
    {
        var a = await _api.Member("mat04-a");
        var stranger = await _api.Member("mat04-s", female: true);
        (await _api.Post("/api/couples/invitations", a.Token, new { userId = stranger.Id })).FailsWith("MAT_COUPLE_NOT_ELIGIBLE");

        var (x, y, coupleId) = await _api.Couple("mat04-cp");
        Assert.Equal("active", await CoupleStatus(coupleId));
        Assert.Equal(y.Id, Guid.Parse((await _api.Get("/api/couple", x.Token)).Ok()["partner"].GetProperty("id").GetString()!));

        var z = await _api.Member("mat04-z", female: true);
        (await _api.Post("/api/matching/swipes", x.Token, new { toUserId = z.Id, action = "like" })).Ok();
        (await _api.Post("/api/matching/swipes", z.Token, new { toUserId = x.Id, action = "like" })).Ok();
        (await _api.Post("/api/couples/invitations", z.Token, new { userId = x.Id })).FailsWith("MAT_ALREADY_IN_COUPLE");
    }

    /// <summary>BR-MAT-13: người nhận từ chối thì người gửi mời lại được ngay; người gửi rút lời mời.</summary>
    [Fact]
    public async Task BR_MAT_13_decline_allows_reinvite_and_sender_can_cancel()
    {
        var (a, b, _) = await _api.Matched("mat13");
        var first = (await _api.Post("/api/couples/invitations", a.Token, new { userId = b.Id })).Ok().Id;
        (await _api.Post($"/api/couples/invitations/{first}/decline", b.Token)).Ok();

        var second = (await _api.Post("/api/couples/invitations", a.Token, new { userId = b.Id })).Ok().Id;
        (await _api.Post($"/api/couples/invitations/{second}/cancel", b.Token)).FailsWith("MAT_COUPLE_INVITE_NOT_FOUND");
        (await _api.Post($"/api/couples/invitations/{second}/cancel", a.Token)).Ok();

        Assert.Equal(("declined", "cancelled"), (await CoupleStatus(Guid.Parse(first)), await CoupleStatus(Guid.Parse(second))));
    }

    /// <summary>
    /// BR-MAT-14, BR-MAT-15: một bên kết thúc Couple, người kia nhận thông báo, match tự hủy. BR-MAT-17: từng là Couple thì mời lại
    /// được dù không còn match; chấp nhận thì match cũ trở lại active.
    /// </summary>
    [Fact]
    public async Task BR_MAT_14_BR_MAT_15_BR_MAT_17_end_couple_unmatches_and_former_couple_can_reinvite()
    {
        var (a, b, coupleId) = await _api.Couple("mat14");
        var matchId = await ApiFixture.ScalarAsync<Guid>(
            "select id from matches where (user1_id=@a and user2_id=@b) or (user1_id=@b and user2_id=@a)", ("a", a.Id), ("b", b.Id));

        (await _api.Post("/api/couple/end", a.Token)).Ok();

        Assert.Equal(("ended", "unmatched"), (await CoupleStatus(coupleId), await MatchStatus(matchId)));
        Assert.Equal(1, await Notifications(b, "couple_ended"));
        (await _api.Get("/api/couple", b.Token)).FailsWith("MAT_COUPLE_NOT_FOUND");
        Assert.Null((await _api.Get($"/api/users/{a.Id}", b.Token)).Ok()["profile"].GetProperty("couplePartner").GetString());

        var again = (await _api.Post("/api/couples/invitations", b.Token, new { userId = a.Id })).Ok().Id;
        (await _api.Post($"/api/couples/invitations/{again}/accept", a.Token)).Ok();
        Assert.Equal("active", await MatchStatus(matchId));
        Assert.DoesNotContain(b.Id, (await _api.Get("/api/matching/suggestions", a.Token)).Ok().Body.EnumerateArray().Select(IdOf));
    }

    /// <summary>BR-MAT-05: Couple hiện trên hồ sơ khi cả hai cùng bật công khai.</summary>
    [Fact]
    public async Task BR_MAT_05_couple_public_only_when_both_enable()
    {
        var (a, b, _) = await _api.Couple("mat05");
        var viewer = await _api.Member("mat05-v");

        (await _api.Patch("/api/couple", a.Token, new { isPublic = true })).Ok();
        Assert.False((await _api.Get("/api/couple", a.Token)).Ok()["isPublic"].GetBoolean());
        Assert.Equal(JsonValueKind.Null, (await _api.Get($"/api/users/{a.Id}", viewer.Token)).Ok()["profile"].GetProperty("couplePartner").ValueKind);

        (await _api.Patch("/api/couple", b.Token, new { isPublic = true })).Ok();
        Assert.True((await _api.Get("/api/couple", a.Token)).Ok()["isPublic"].GetBoolean());
        Assert.Equal(b.Id.ToString(), (await _api.Get($"/api/users/{a.Id}", viewer.Token)).Ok()["profile"].GetProperty("couplePartner").GetProperty("id").GetString());
    }

    // ---------- Kết nối, follow ----------

    /// <summary>BR-MAT-07, BR-MAT-09: kết nối hai chiều, chấp nhận thì tự follow nhau. BR-MAT-21: hủy kết nối không báo, follow giữ nguyên, kết nối lại được.</summary>
    [Fact]
    public async Task BR_MAT_07_BR_MAT_09_BR_MAT_21_connection_accept_follows_both_and_remove_keeps_follows()
    {
        var a = await _api.Member("mat07-a");
        var b = await _api.Member("mat07-b");
        var id = (await _api.Post("/api/connections", a.Token, new { userId = b.Id })).Ok().Id;
        Assert.Equal(1, await Notifications(b, "connection_request"));
        (await _api.Post("/api/connections", b.Token, new { userId = a.Id })).FailsWith("MAT_CONNECTION_PENDING");
        (await _api.Post($"/api/connections/{id}/accept", b.Token)).Ok();

        Assert.Equal((1, 1), (await Follows(a, b), await Follows(b, a)));
        Assert.Equal(1, await Notifications(a, "connection_accepted"));
        Assert.True(HasUser((await _api.Get("/api/connections", a.Token)).Ok(), b));

        var before = await ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", b.Id));
        (await _api.Post($"/api/connections/{id}/remove", a.Token)).Ok();
        Assert.Equal(before, await ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", b.Id)));
        Assert.Equal((1, 1), (await Follows(a, b), await Follows(b, a)));
        (await _api.Post("/api/connections", b.Token, new { userId = a.Id })).Ok();
    }

    /// <summary>BR-MAT-22: người gửi rút lời mời; người nhận từ chối thì người gửi không nhận thông báo và gửi lại được ngay.</summary>
    [Fact]
    public async Task BR_MAT_22_cancel_and_decline_connection_then_resend()
    {
        var a = await _api.Member("mat22-a");
        var b = await _api.Member("mat22-b");
        var first = (await _api.Post("/api/connections", a.Token, new { userId = b.Id })).Ok().Id;
        (await _api.Post($"/api/connections/{first}/cancel", a.Token)).Ok();

        var second = (await _api.Post("/api/connections", a.Token, new { userId = b.Id })).Ok().Id;
        var before = await ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", a.Id));
        (await _api.Post($"/api/connections/{second}/decline", b.Token)).Ok();
        Assert.Equal(before, await ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", a.Id)));

        (await _api.Post("/api/connections", a.Token, new { userId = b.Id })).Ok();
    }

    /// <summary>BR-MAT-08: follow một chiều, không cần đồng ý; follow được người và Shop; tự follow mình thì lỗi.</summary>
    [Fact]
    public async Task BR_MAT_08_follow_is_one_way_for_users_and_shops()
    {
        var a = await _api.Member("mat08-a");
        var b = await _api.Member("mat08-b");
        var (_, shopId, _) = await _api.Shop("mat08-s");

        (await _api.Put($"/api/follows/users/{b.Id}", a.Token)).Ok();
        (await _api.Put($"/api/follows/shops/{shopId}", a.Token)).Ok();
        (await _api.Put($"/api/follows/users/{a.Id}", a.Token)).FailsWith("MAT_CANNOT_FOLLOW_SELF");

        Assert.Equal((1, 0), (await Follows(a, b), await Follows(b, a)));
        Assert.True(HasUser((await _api.Get("/api/me/followers", b.Token)).Ok(), a));
        Assert.Single((await _api.Get("/api/me/following/shops", a.Token)).Ok()["items"].EnumerateArray());
        Assert.Equal(204, (await _api.Delete($"/api/follows/users/{b.Id}", a.Token)).Status);
        Assert.Equal(0, await Follows(a, b));
    }

    // ---------- Chặn, tìm người ----------

    /// <summary>
    /// BR-MAT-10, BR-MAT-11: chặn thì Couple kết thúc, match hủy, lời mời kết nối đang chờ hủy, follow hai chiều bị gỡ, không thấy hồ sơ
    /// và tìm kiếm của nhau, không nhắn được; người bị chặn không nhận thông báo.
    /// </summary>
    [Fact]
    public async Task BR_MAT_10_BR_MAT_11_block_ends_couple_and_hides_both_ways()
    {
        var (a, b, coupleId) = await _api.Couple("mat10");
        var matchId = await ApiFixture.ScalarAsync<Guid>(
            "select id from matches where (user1_id=@a and user2_id=@b) or (user1_id=@b and user2_id=@a)", ("a", a.Id), ("b", b.Id));
        (await _api.Put($"/api/follows/users/{b.Id}", a.Token)).Ok();
        (await _api.Put($"/api/follows/users/{a.Id}", b.Token)).Ok();
        var conn = Guid.Parse((await _api.Post("/api/connections", b.Token, new { userId = a.Id })).Ok().Id);
        var before = await ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", b.Id));

        (await _api.Put($"/api/blocks/{b.Id}", a.Token)).Ok();

        Assert.Equal(("ended", "unmatched"), (await CoupleStatus(coupleId), await MatchStatus(matchId)));
        Assert.Equal("cancelled", await ApiFixture.ScalarAsync<string>("select status from connections where id = @id", ("id", conn)));
        Assert.Equal((0, 0), (await Follows(a, b), await Follows(b, a)));
        Assert.Equal(before, await ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", b.Id)));
        (await _api.Get($"/api/users/{a.Id}", b.Token)).FailsWith("MAT_USER_NOT_FOUND");
        (await _api.Get($"/api/users/{b.Id}", a.Token)).FailsWith("MAT_USER_NOT_FOUND");
        Assert.False(HasUser((await _api.Get($"/api/users/search?q={Uri.EscapeDataString("T mat10-a")}", b.Token)).Ok(), a));
        Assert.True((await _api.Post("/api/conversations/direct", b.Token, new { userId = a.Id })).Status is >= 400 and < 500);
    }

    /// <summary>BR-MAT-23: bỏ chặn thì không tự khôi phục quan hệ; tìm thấy lại nhau, kết nối và follow lại được, không hiện lại trong ghép đôi.</summary>
    [Fact]
    public async Task BR_MAT_23_unblock_restores_nothing_but_allows_new_relations()
    {
        var (a, b, matchId) = await _api.Matched("mat23");
        (await _api.Put($"/api/blocks/{b.Id}", a.Token)).Ok();
        Assert.Equal(204, (await _api.Delete($"/api/blocks/{b.Id}", a.Token)).Status);

        Assert.Equal("unmatched", await MatchStatus(matchId));
        (await _api.Get($"/api/users/{a.Id}", b.Token)).Ok();
        Assert.True(HasUser((await _api.Get($"/api/users/search?q={Uri.EscapeDataString("T mat23-b")}", a.Token)).Ok(), b));
        (await _api.Put($"/api/follows/users/{b.Id}", a.Token)).Ok();
        (await _api.Post("/api/connections", a.Token, new { userId = b.Id })).Ok();
        Assert.DoesNotContain(b.Id, (await _api.Get("/api/matching/suggestions", a.Token)).Ok().Body.EnumerateArray().Select(IdOf));
    }

    /// <summary>BR-MAT-25: tìm người bằng tên.</summary>
    [Fact]
    public async Task BR_MAT_25_search_users_by_name()
    {
        var a = await _api.Member("mat25-a");
        var b = await _api.Member("mat25-zeta");

        Assert.True(HasUser((await _api.Get($"/api/users/search?q={Uri.EscapeDataString("mat25-zeta")}", a.Token)).Ok(), b));
    }
}
