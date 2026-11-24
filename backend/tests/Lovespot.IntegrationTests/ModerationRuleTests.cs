using Lovespot.Business.Jobs;
using Lovespot.DataAccess.Locking;
using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Lovespot.IntegrationTests;

/// <summary>Kiểm duyệt: tự gắn cờ theo ngưỡng, hiệu lực ban, báo cáo khi đã chặn, tự khóa và bị khóa, kháng nghị ban.</summary>
[Collection(ApiCollection.Name)]
public sealed class ModerationRuleTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private async Task RaiseFlags()
    {
        using var scope = fixture.Services.CreateScope();
        var job = scope.ServiceProvider.GetServices<IScheduledJob>().Single(j => j.Name == "raise-moderation-flags");
        Assert.True(await scope.ServiceProvider.GetRequiredService<IExclusiveLock>().TryRunAsync(job.LockKey, job.RunAsync, CancellationToken.None));
    }

    private static Task<int> Flags(Who who, string kind) => ApiClient.Count(
        "select count(*) from reports where source = 'system' and target_type = 'user' and target_id = @u and reason like @k",
        ("u", who.Id), ("k", kind + "%"));

    private static Task<int> Violation(string action) =>
        ApiFixture.ScalarAsync<int>("select id from violation_types where default_action = @a order by id limit 1", ("a", action));

    /// <summary>Đơn đã xác nhận rồi được Shop ghi không đến; giờ hẹn lùi về <paramref name="daysAgo"/> ngày trước.</summary>
    private async Task NoShow(Who customer, Who owner, Guid shopId, int daysAgo)
    {
        var id = Guid.Parse((await _api.Post("/api/bookings", customer.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 })).Ok().Id);
        (await _api.Post($"/api/shop/bookings/{id}/confirm", owner.Token)).Ok();
        await ApiFixture.ExecuteAsync("update bookings set booking_time = now() - interval '1 hour' where id = @id", ("id", id));
        (await _api.Post($"/api/shop/bookings/{id}/no-show", owner.Token)).Ok();
        await ApiFixture.ExecuteAsync("update bookings set booking_time = now() - make_interval(days => @d) - interval '1 hour' where id = @id", ("d", daysAgo), ("id", id));
    }

    private async Task ShopCancel(Who customer, Who owner, Guid shopId)
    {
        var id = (await _api.Post("/api/bookings", customer.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(5)), partySize = 2 })).Ok().Id;
        (await _api.Post($"/api/shop/bookings/{id}/confirm", owner.Token)).Ok();
        (await _api.Post($"/api/shop/bookings/{id}/cancel", owner.Token, new { reason = "Quán đóng cửa đột xuất" })).Ok();
    }

    // ---------- Tự gắn cờ ----------

    /// <summary>
    /// BR-MOD-17, BR-MOD-04, BR-MOD-14: khách không đến 3 lần trong 90 ngày thì có một cờ nguồn hệ thống trong hàng đợi, tài khoản
    /// vẫn active; lần ngoài 90 ngày không tính; chạy lại không tạo cờ trùng.
    /// </summary>
    [Fact]
    public async Task BR_MOD_17_no_show_three_times_in_90_days_raises_one_flag()
    {
        var (owner, shopId, _) = await _api.Shop("flag-ns-s");
        var repeat = await _api.Member("flag-ns-a");
        var old = await _api.Member("flag-ns-b");
        foreach (var days in new[] { 1, 10, 80 })
        {
            await NoShow(repeat, owner, shopId, days);
        }

        foreach (var days in new[] { 1, 10, 100 })
        {
            await NoShow(old, owner, shopId, days);
        }

        await RaiseFlags();
        await RaiseFlags();

        Assert.Equal((1, 0), (await Flags(repeat, "[no_show]"), await Flags(old, "[no_show]")));
        Assert.Equal("active", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", repeat.Id)));
        var queue = (await _api.Get("/api/admin/reports?status=open", (await _api.Staff()).Token)).Ok()["items"].EnumerateArray();
        Assert.Contains(queue, r => r.GetProperty("targetId").GetString() == repeat.Id.ToString() && r.GetProperty("source").GetString() == "system");
    }

    /// <summary>BR-MOD-17, BR-BKG-16: Shop hủy đơn đã xác nhận 3 lần trong 30 ngày thì gắn cờ chủ Shop.</summary>
    [Fact]
    public async Task BR_MOD_17_shop_cancelling_three_confirmed_bookings_raises_flag()
    {
        var (owner, shopId, _) = await _api.Shop("flag-sc-s");
        var (calm, calmShop, _) = await _api.Shop("flag-sc-calm");
        var customer = await _api.Member("flag-sc-c");
        for (var i = 0; i < 3; i++)
        {
            await ShopCancel(customer, owner, shopId);
        }

        for (var i = 0; i < 2; i++)
        {
            await ShopCancel(customer, calm, calmShop);
        }

        await RaiseFlags();

        Assert.Equal((1, 0), (await Flags(owner, "[shop_cancel]"), await Flags(calm, "[shop_cancel]")));
    }

    /// <summary>BR-MOD-17, BR-ADM-12: Admin hạ ngưỡng thì lần quét sau dùng ngưỡng mới.</summary>
    [Fact]
    public async Task BR_MOD_17_admin_threshold_applies_on_next_scan()
    {
        const string key = "moderation.no_show_flag_threshold";
        var admin = await _api.Admin();
        var original = await ApiFixture.ScalarAsync<int>("select (value #>> '{}')::int from system_settings where key = @k", ("k", key));
        var (owner, shopId, _) = await _api.Shop("flag-th-s");
        var m = await _api.Member("flag-th");
        await NoShow(m, owner, shopId, 1);

        await RaiseFlags();
        Assert.Equal(0, await Flags(m, "[no_show]"));
        try
        {
            (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 1, reason = "Thử ngưỡng" })).Ok();
            await RaiseFlags();
            Assert.Equal(1, await Flags(m, "[no_show]"));
        }
        finally
        {
            (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = original, reason = "Trả lại sau test" })).Ok();
        }
    }

    // ---------- Ban ----------

    /// <summary>BR-MOD-05: loại lỗi rất nghiêm trọng (mặc định ban) thì chỉ Admin xử lý, bị ban ngay.</summary>
    [Fact]
    public async Task BR_MOD_05_very_serious_violation_is_banned_by_admin_only()
    {
        var m = await _api.Member("mod05");
        var fraud = await Violation("ban");

        (await _api.SanctionViaReport(await _api.Staff(), m.Id,
            new { violationTypeId = fraud, type = "suspend", durationDays = 7, reason = "Lừa đảo" })).FailsWith("MOD_ADMIN_ONLY");
        (await _api.Post($"/api/admin/users/{m.Id}/sanctions", (await _api.Admin()).Token,
            new { violationTypeId = fraud, type = "ban", reason = "Lừa đảo" })).Ok();

        Assert.Equal("banned", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", m.Id)));
    }

    /// <summary>
    /// BR-MOD-18: bị ban thì Couple kết thúc, người kia nhận couple_ended; đơn chưa tới giờ của người bị ban tự hủy bởi hệ thống,
    /// Shop nhận thông báo. Đơn của khách ở quán có chủ bị ban cũng tự hủy, khách nhận thông báo.
    /// </summary>
    [Fact]
    public async Task BR_MOD_18_ban_ends_couple_and_cancels_upcoming_bookings_both_sides()
    {
        var admin = await _api.Admin();
        var (a, partner, coupleId) = await _api.Couple("mod18");
        var (owner, shopId, _) = await _api.Shop("mod18-s");
        var own = Guid.Parse((await _api.Post("/api/bookings", a.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(3)), partySize = 2 })).Ok().Id);
        (await _api.Post($"/api/shop/bookings/{own}/confirm", owner.Token)).Ok();
        var ownerNotes = await ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'booking_update'", ("u", owner.Id));

        (await _api.Post($"/api/admin/users/{a.Id}/sanctions", admin.Token, new { violationTypeId = await Violation("ban"), type = "ban", reason = "Lừa đảo" })).Ok();

        Assert.Equal("ended", await ApiFixture.ScalarAsync<string>("select status from couples where id = @id", ("id", coupleId)));
        Assert.Equal(1, await ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'couple_ended'", ("u", partner.Id)));
        Assert.Equal(("cancelled", "system"), (
            await ApiFixture.ScalarAsync<string>("select status from bookings where id = @id", ("id", own)),
            await ApiFixture.ScalarAsync<string>("select cancelled_by from bookings where id = @id", ("id", own))));
        Assert.Equal(ownerNotes + 1, await ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'booking_update'", ("u", owner.Id)));

        var customer = await _api.Member("mod18-c");
        var atShop = Guid.Parse((await _api.Post("/api/bookings", customer.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(3)), partySize = 2 })).Ok().Id);
        var customerNotes = await ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'booking_update'", ("u", customer.Id));
        (await _api.Post($"/api/admin/users/{owner.Id}/sanctions", admin.Token, new { violationTypeId = await Violation("ban"), type = "ban", reason = "Lừa đảo" })).Ok();

        Assert.Equal("cancelled", await ApiFixture.ScalarAsync<string>("select status from bookings where id = @id", ("id", atShop)));
        Assert.Equal(customerNotes + 1, await ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'booking_update'", ("u", customer.Id)));
    }

    /// <summary>BR-MOD-10, BR-MOD-07: kháng nghị cho ban do Admin xử lý; chấp nhận thì gỡ xử phạt, ghi người gỡ và thời điểm.</summary>
    [Fact]
    public async Task BR_MOD_10_ban_appeal_handled_by_admin_and_accept_lifts()
    {
        var m = await _api.Member("mod10");
        var sanction = (await _api.Post($"/api/admin/users/{m.Id}/sanctions", (await _api.Admin()).Token,
            new { violationTypeId = await Violation("ban"), type = "ban", reason = "Lừa đảo" })).Ok().Id;
        var appeal = (await _api.Post($"/api/me/sanctions/{sanction}/appeals", m.Token, new { content = "Tôi bị nhầm" })).Ok().Id;

        Assert.Equal(403, (await _api.Post($"/api/admin/appeals/{appeal}/accept", (await _api.Staff()).Token, new { })).Status);
        (await _api.Post($"/api/admin/appeals/{appeal}/accept", (await _api.Admin()).Token, new { })).Ok();

        Assert.Equal("active", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", m.Id)));
        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from user_sanctions where id = @id and lifted_at is not null and lifted_by is not null", ("id", Guid.Parse(sanction))));
    }

    // ---------- Chặn, tự khóa ----------

    /// <summary>BR-MOD-19: đã chặn nhau vẫn báo cáo được tài khoản và tin nhắn trong lịch sử; bài đã ẩn với nhau thì không.</summary>
    [Fact]
    public async Task BR_MOD_19_blocked_users_can_report_account_and_messages_not_hidden_posts()
    {
        var (a, b, _) = await _api.Matched("mod19");
        var conversation = (await _api.Post("/api/conversations/direct", a.Token, new { userId = b.Id })).Ok().Id;
        var message = (await _api.Post($"/api/conversations/{conversation}/messages", a.Token, new { content = "Tin quấy rối" })).Ok().Id;
        var place = await _api.Place(a, "Quán mod19");
        var post = (await _api.Post("/api/posts", a.Token, new { postType = "recommend", placeId = place, content = "bài" })).Ok().Id;

        (await _api.Put($"/api/blocks/{b.Id}", a.Token)).Ok();

        (await _api.Post("/api/reports", b.Token, new { targetType = "user", targetId = a.Id, reason = "Quấy rối" })).Ok();
        (await _api.Post("/api/reports", b.Token, new { targetType = "message", targetId = message, reason = "Quấy rối" })).Ok();
        (await _api.Post("/api/reports", b.Token, new { targetType = "post", targetId = post, reason = "x" })).Fails(404, "MOD_TARGET_NOT_FOUND");
        (await _api.Post("/api/reports", a.Token, new { targetType = "user", targetId = b.Id, reason = "Làm phiền" })).Ok();
    }

    /// <summary>BR-MOD-20: đang tự khóa mà bị khóa, Staff gỡ sớm thì về tự khóa (không tự mở); đăng nhập lại thì mở (BR-ACC-08).</summary>
    [Fact]
    public async Task BR_MOD_20_lifting_suspension_of_deactivated_user_returns_to_deactivated()
    {
        var m = await _api.Member("mod20");
        var staff = await _api.Staff();
        (await _api.Post("/api/me/deactivate", m.Token, new { cancelUpcomingBookings = false })).Ok();
        // Tài khoản tự khóa bị ẩn nên không báo cáo được: Admin phạt trực tiếp (BR-MOD-21), Staff gỡ.
        var sanction = (await _api.Post($"/api/admin/users/{m.Id}/sanctions", (await _api.Admin()).Token,
            new { violationTypeId = await Violation("suspend"), type = "suspend", durationDays = 7, reason = "Quấy rối" })).Ok().Id;
        Assert.Equal("suspended", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", m.Id)));

        (await _api.Post($"/api/admin/sanctions/{sanction}/lift", staff.Token, new { liftType = "wrong_decision", reason = "Xử nhầm" })).Ok();

        Assert.Equal("deactivated", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", m.Id)));
        Assert.True((await _api.Post("/api/me/sign-in", m.Token)).Ok()["reactivated"].GetBoolean());
        Assert.Equal("active", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", m.Id)));
    }
}
