using System.Text.Json;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// Web quản trị, màn Báo cáo và xử phạt, Kháng nghị (UC-MOD-02..05, UC-MOD-07): phân quyền Staff, Admin và dữ liệu màn hình cần.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdminModerationTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<int> Violation(string action) =>
        ApiFixture.ScalarAsync<int>("select id from violation_types where default_action = @a order by id limit 1", ("a", action));

    /// <summary>Hàng đợi kháng nghị xếp cũ trước: duyệt hết các trang để tìm kháng nghị của test.</summary>
    private async Task<JsonElement> FindAppeal(Who viewer, string appealId)
    {
        for (var page = 1; ; page++)
        {
            var res = (await _api.Get($"/api/admin/appeals?status=all&page={page}&pageSize=50", viewer.Token)).Ok();
            foreach (var item in res["items"].EnumerateArray())
            {
                if (item.GetProperty("id").GetString() == appealId)
                {
                    return item;
                }
            }

            Assert.True(res["hasMore"].GetBoolean(), $"Không thấy kháng nghị {appealId} trong hàng đợi.");
        }
    }

    /// <summary>
    /// UC-MOD-07, BR-MOD-10: hàng đợi kháng nghị kèm người kháng nghị và xử phạt gốc; Staff thấy kháng nghị ban nhưng không xử lý
    /// được (canHandle = false), Admin xử lý được; kháng nghị khóa có thời hạn thì Staff xử lý được.
    /// </summary>
    [Fact]
    public async Task UC_MOD_07_appeal_queue_shows_sanction_and_who_can_handle()
    {
        var staff = await _api.Staff();
        var admin = await _api.Admin();
        var suspended = await _api.Member("adm-appeal-s");
        var banned = await _api.Member("adm-appeal-b");

        var suspend = ApiClient.SanctionId((await _api.SanctionViaReport(staff, suspended.Id,
            new { violationTypeId = await Violation("suspend"), type = "suspend", durationDays = 7, reason = "Quấy rối" })).Ok());
        var ban = (await _api.Post($"/api/admin/users/{banned.Id}/sanctions", admin.Token,
            new { violationTypeId = await Violation("ban"), type = "ban", reason = "Lừa đảo" })).Ok().Id;
        var suspendAppeal = (await _api.Post($"/api/me/sanctions/{suspend}/appeals", suspended.Token, new { content = "Xin xem lại" })).Ok().Id;
        var banAppeal = (await _api.Post($"/api/me/sanctions/{ban}/appeals", banned.Token, new { content = "Tôi bị nhầm" })).Ok().Id;

        var s = await FindAppeal(staff, suspendAppeal);
        Assert.Equal("pending", s.GetProperty("status").GetString());
        Assert.Equal(suspended.Id.ToString(), s.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal("suspended", s.GetProperty("userStatus").GetString());
        Assert.Equal("suspend", s.GetProperty("sanction").GetProperty("type").GetString());
        Assert.Equal("Quấy rối", s.GetProperty("sanction").GetProperty("reason").GetString());
        Assert.Equal(1, s.GetProperty("sanction").GetProperty("appealsUsed").GetInt32());
        Assert.True(s.GetProperty("canHandle").GetBoolean());

        var b = await FindAppeal(staff, banAppeal);
        Assert.Equal("ban", b.GetProperty("sanction").GetProperty("type").GetString());
        Assert.False(b.GetProperty("canHandle").GetBoolean());
        Assert.True((await FindAppeal(admin, banAppeal)).GetProperty("canHandle").GetBoolean());

        // Staff chấp nhận kháng nghị khóa: xử phạt được gỡ, tài khoản mở lại (BR-MOD-07, BR-MOD-08).
        (await _api.Post($"/api/admin/appeals/{suspendAppeal}/accept", staff.Token, new { response = "Chấp nhận" })).Ok();
        var accepted = await FindAppeal(staff, suspendAppeal);
        Assert.Equal("accepted", accepted.GetProperty("status").GetString());
        Assert.Equal("wrong_decision", accepted.GetProperty("sanction").GetProperty("liftType").GetString());
        Assert.Equal("active", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", suspended.Id)));
    }

    /// <summary>Member, Shop không vào được API quản trị kiểm duyệt; chưa đăng nhập thì 401.</summary>
    [Fact]
    public async Task Moderation_admin_api_is_staff_or_admin_only()
    {
        var member = await _api.Member("adm-mod-forbid");
        var (owner, _, _) = await _api.Shop("adm-mod-forbid-shop");

        foreach (var path in new[] { "/api/admin/reports", "/api/admin/appeals", "/api/admin/violation-types" })
        {
            (await _api.Get(path, member.Token)).Fails(403);
            (await _api.Get(path, owner.Token)).Fails(403);
            (await _api.Get(path)).Fails(401);
            (await _api.Get(path, (await _api.Staff()).Token)).Ok();
        }

        (await _api.Post($"/api/admin/users/{member.Id}/sanctions", owner.Token,
            new { violationTypeId = await Violation("warning"), type = "warning", reason = "x" })).Fails(403);
    }

    /// <summary>BR-MOD-15: danh mục loại lỗi do Admin sửa; Staff chỉ xem để chọn khi xử phạt.</summary>
    [Fact]
    public async Task BR_MOD_15_only_admin_manages_violation_types()
    {
        var staff = await _api.Staff();
        var admin = await _api.Admin();
        var name = $"Loại lỗi {ApiClient.Run("vt")}";

        (await _api.Post("/api/admin/violation-types", staff.Token, new { name, severity = "low", defaultAction = "warning" }))
            .FailsWith("MOD_ADMIN_ONLY");
        var id = (await _api.Post("/api/admin/violation-types", admin.Token, new { name, severity = "low", defaultAction = "warning" })).Ok().Id;
        (await _api.Patch($"/api/admin/violation-types/{id}", staff.Token, new { severity = "medium" })).FailsWith("MOD_ADMIN_ONLY");
        (await _api.Patch($"/api/admin/violation-types/{id}", admin.Token, new { severity = "medium" })).Ok();

        var listed = (await _api.Get("/api/admin/violation-types", staff.Token)).Ok().Body.EnumerateArray()
            .Single(v => v.GetProperty("id").GetInt32().ToString() == id);
        Assert.Equal("medium", listed.GetProperty("severity").GetString());
    }

    /// <summary>
    /// UC-MOD-05, BR-MOD-07: gỡ bắt buộc chọn loại gỡ và nhập lý do, ghi người gỡ, thời điểm, loại gỡ, giữ quyết định gốc; Staff
    /// không gỡ được ban (chỉ Admin). Lần gỡ được ghi nhật ký với người thực hiện là Staff (BR-ADM-02, BR-ADM-03).
    /// </summary>
    [Fact]
    public async Task UC_MOD_05_lift_requires_type_and_reason_keeps_decision_and_is_audited()
    {
        var staff = await _api.Staff();
        var admin = await _api.Admin();
        var member = await _api.Member("adm-lift");
        var suspend = ApiClient.SanctionId((await _api.SanctionViaReport(staff, member.Id,
            new { violationTypeId = await Violation("suspend"), type = "suspend", durationDays = 3, reason = "Spam" })).Ok());

        (await _api.Post($"/api/admin/sanctions/{suspend}/lift", staff.Token, new { liftType = "early_lift", reason = " " }))
            .Fails(400, "VALIDATION_FAILED");
        (await _api.Post($"/api/admin/sanctions/{suspend}/lift", staff.Token, new { reason = "Thiếu loại gỡ" })).Fails(400, "VALIDATION_FAILED");
        var lifted = (await _api.Post($"/api/admin/sanctions/{suspend}/lift", staff.Token,
            new { liftType = "wrong_decision", reason = "Xử nhầm người" })).Ok();
        Assert.Equal("Xử nhầm người", lifted["liftReason"].GetString());
        Assert.Equal("wrong_decision", lifted["liftType"].GetString());
        Assert.Equal("Spam", lifted["reason"].GetString());
        Assert.False(lifted["inEffect"].GetBoolean());
        (await _api.Post($"/api/admin/sanctions/{suspend}/lift", staff.Token, new { liftType = "early_lift", reason = "Lần nữa" }))
            .FailsWith("MOD_ALREADY_LIFTED");

        Assert.Equal(1, await ApiClient.Count(
            """
            select count(*) from audit_logs
            where table_name = 'user_sanctions' and record_id = @id and action = 'update'
              and actor_type = 'user' and actor_id = @staff and new_data->>'lift_reason' = 'Xử nhầm người'
              and new_data->>'lift_type' = 'wrong_decision'
            """,
            ("id", suspend), ("staff", staff.Id)));

        var other = await _api.Member("adm-lift-ban");
        var ban = (await _api.Post($"/api/admin/users/{other.Id}/sanctions", admin.Token,
            new { violationTypeId = await Violation("ban"), type = "ban", reason = "Lừa đảo" })).Ok().Id;
        (await _api.Post($"/api/admin/sanctions/{ban}/lift", staff.Token, new { liftType = "early_lift", reason = "x" })).FailsWith("MOD_ADMIN_ONLY");
        (await _api.Post($"/api/admin/sanctions/{ban}/lift", admin.Token, new { liftType = "early_lift", reason = "Đã xác minh lại" })).Ok();

        // Lịch sử xử phạt không bị xóa: cả hai vẫn còn trong danh sách của người dùng.
        Assert.Single((await _api.Get($"/api/admin/users/{member.Id}/sanctions", staff.Token)).Ok().Body.EnumerateArray());
    }

    /// <summary>
    /// BR-MOD-02: báo cáo địa điểm sai thông tin thì ẩn (hoặc sửa) địa điểm, không phạt ai. BR-MOD-06: chi tiết báo cáo người dùng
    /// có số lần vi phạm trước đó.
    /// </summary>
    [Fact]
    public async Task BR_MOD_02_place_report_hides_place_without_sanction_and_BR_MOD_06_detail_counts_violations()
    {
        var staff = await _api.Staff();
        var reporter = await _api.Member("adm-rep");
        var target = await _api.Member("adm-rep-target");
        var place = await _api.Place(reporter, $"Quán {ApiClient.Run("adm-rep")}");

        var placeReport = (await _api.Post("/api/reports", reporter.Token, new { targetType = "place", targetId = place, reason = "Sai địa chỉ" })).Ok().Id;
        (await _api.Post($"/api/admin/reports/{placeReport}/resolve", staff.Token, new
        {
            note = "Đã ẩn",
            hideContent = true,
            sanction = new { violationTypeId = await Violation("warning"), type = "warning", reason = "x" },
        })).FailsWith("MOD_NO_OFFENDER");
        var placeDetail = (await _api.Get($"/api/admin/reports/{placeReport}", staff.Token)).Ok();
        Assert.True(placeDetail["offender"].ValueKind == JsonValueKind.Null);
        (await _api.Post($"/api/admin/reports/{placeReport}/resolve", staff.Token, new { note = "Đã ẩn quán sai địa chỉ", hideContent = true })).Ok();
        Assert.Equal("hidden", await ApiFixture.ScalarAsync<string>("select status from places where id = @p", ("p", place)));
        Assert.Equal(0, await ApiClient.Count("select count(*) from user_sanctions where report_id = @r", ("r", Guid.Parse(placeReport))));

        (await _api.SanctionViaReport(staff, target.Id,
            new { violationTypeId = await Violation("warning"), type = "warning", reason = "Lần trước" })).Ok();
        var userReport = (await _api.Post("/api/reports", reporter.Token, new { targetType = "user", targetId = target.Id, reason = "Quấy rối" })).Ok().Id;
        var detail = (await _api.Get($"/api/admin/reports/{userReport}", staff.Token)).Ok();
        Assert.Equal(1, detail["offender"].GetProperty("violationCount").GetInt32());
        Assert.Empty(detail["sanctions"].EnumerateArray());  // xử phạt ra từ chính báo cáo này; lịch sử ở /users/{id}/sanctions
        (await _api.Post($"/api/admin/reports/{userReport}/reject", staff.Token, new { note = "Không đủ căn cứ" })).Ok();
        (await _api.Post($"/api/admin/reports/{userReport}/reject", staff.Token, new { note = "Lần nữa" })).FailsWith("MOD_REPORT_NOT_OPEN");
    }

    /// <summary>Số lần vi phạm của <paramref name="who"/> như Staff thấy ở chi tiết một báo cáo mới về người đó.</summary>
    private async Task<int> ViolationCount(Who who)
    {
        var reporter = await _api.Member("adm-count-rep");
        var report = (await _api.Post("/api/reports", reporter.Token, new { targetType = "user", targetId = who.Id, reason = "Đếm" })).Ok().Id;
        return (await _api.Get($"/api/admin/reports/{report}", (await _api.Staff()).Token)).Ok()["offender"].GetProperty("violationCount").GetInt32();
    }

    /// <summary>
    /// BR-MOD-06, BR-MOD-07: đếm vi phạm bỏ các lần gỡ vì Xử sai (kể cả kháng nghị được chấp nhận), vẫn tính Gỡ sớm; chỉ đếm
    /// trong moderation.violation_window_months tháng gần nhất (mặc định 12). Admin đổi khoảng này (bắt buộc lý do) thì áp dụng
    /// ngay; Staff không đổi được.
    /// </summary>
    [Fact]
    public async Task BR_MOD_06_counts_only_recent_months_and_skips_wrong_decisions()
    {
        var staff = await _api.Staff();
        var admin = await _api.Admin();
        var member = await _api.Member("adm-count");
        var warning = await Violation("warning");
        async Task<string> Warn(string reason) => ApiClient.SanctionId((await _api.SanctionViaReport(staff, member.Id,
            new { violationTypeId = warning, type = "warning", reason })).Ok());

        var early = await Warn("Lần 1");
        var wrong = await Warn("Lần 2");
        var old = await Warn("Lần 3");
        Assert.Equal(3, await ViolationCount(member));

        (await _api.Post($"/api/admin/sanctions/{early}/lift", staff.Token, new { liftType = "early_lift", reason = "Đã cải thiện" })).Ok();
        (await _api.Post($"/api/admin/sanctions/{wrong}/lift", staff.Token, new { liftType = "wrong_decision", reason = "Xử nhầm" })).Ok();
        Assert.Equal(2, await ViolationCount(member));

        // Ngoài 12 tháng gần nhất thì không tính.
        await ApiFixture.ExecuteAsync("update user_sanctions set start_at = now() - interval '13 months' where id = @id", ("id", Guid.Parse(old)));
        Assert.Equal(1, await ViolationCount(member));

        var key = "/api/admin/settings/moderation.violation_window_months";
        (await _api.Put(key, staff.Token, new { value = 24, reason = "Mở rộng" })).Fails(403);
        (await _api.Put(key, admin.Token, new { value = 24 })).Fails(400, "VALIDATION_FAILED");
        (await _api.Put(key, admin.Token, new { value = 0, reason = "Sai" })).Fails(400);
        try
        {
            (await _api.Put(key, admin.Token, new { value = 24, reason = "Xem lại hai năm" })).Ok();
            Assert.Equal(2, await ViolationCount(member));
        }
        finally
        {
            (await _api.Put(key, admin.Token, new { value = 12, reason = "Trả về mặc định" })).Ok();
        }
    }

    /// <summary>
    /// BR-MOD-21: Staff không xử phạt trực tiếp (403 MOD_REPORT_REQUIRED), chỉ khi xử lý báo cáo hoặc cờ hệ thống; Admin xử phạt
    /// trực tiếp được, vẫn bắt buộc loại lỗi và lý do.
    /// </summary>
    [Fact]
    public async Task BR_MOD_21_staff_sanctions_only_through_reports_admin_directly()
    {
        var staff = await _api.Staff();
        var admin = await _api.Admin();
        var member = await _api.Member("adm-direct");
        var warning = await Violation("warning");

        (await _api.Post($"/api/admin/users/{member.Id}/sanctions", staff.Token, new { violationTypeId = warning, type = "warning", reason = "x" }))
            .Fails(403, "MOD_REPORT_REQUIRED");
        Assert.Equal(0, await ApiClient.Count("select count(*) from user_sanctions where user_id = @u", ("u", member.Id)));

        (await _api.Post($"/api/admin/users/{member.Id}/sanctions", admin.Token, new { violationTypeId = warning, type = "warning" }))
            .Fails(400, "VALIDATION_FAILED");
        var direct = (await _api.Post($"/api/admin/users/{member.Id}/sanctions", admin.Token,
            new { violationTypeId = warning, type = "warning", reason = "Admin phạt trực tiếp" })).Ok();
        Assert.True(direct["reportId"].ValueKind == JsonValueKind.Null);

        var viaReport = ApiClient.SanctionId((await _api.SanctionViaReport(staff, member.Id,
            new { violationTypeId = warning, type = "warning", reason = "Từ báo cáo" })).Ok());
        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from user_sanctions where id = @id and report_id is not null and issued_by = @staff",
            ("id", Guid.Parse(viaReport)), ("staff", staff.Id)));
    }

    /// <summary>BR-MOD-07: cơ sở dữ liệu không nhận xử phạt đã gỡ mà thiếu loại gỡ, hoặc loại gỡ lạ.</summary>
    [Fact]
    public async Task BR_MOD_07_database_requires_lift_type_when_lifted()
    {
        var member = await _api.Member("adm-ck");
        var id = Guid.Parse((await _api.Post($"/api/admin/users/{member.Id}/sanctions", (await _api.Admin()).Token,
            new { violationTypeId = await Violation("warning"), type = "warning", reason = "x" })).Ok().Id);

        await Assert.ThrowsAnyAsync<Exception>(() => ApiFixture.ExecuteAsync(
            "update user_sanctions set lifted_at = now(), lifted_by = @a, lift_reason = 'x' where id = @id",
            ("a", Guid.Parse("00000000-0000-0000-0000-000000000001")), ("id", id)));
        await Assert.ThrowsAnyAsync<Exception>(() => ApiFixture.ExecuteAsync(
            "update user_sanctions set lifted_at = now(), lifted_by = @a, lift_reason = 'x', lift_type = 'appeal' where id = @id",
            ("a", Guid.Parse("00000000-0000-0000-0000-000000000001")), ("id", id)));
    }

    /// <summary>
    /// Báo cáo gửi TRƯỚC khi người bị báo cáo tự khóa tài khoản: Staff vẫn mở và xử lý được, kèm xử phạt (BR-MOD-02, BR-MOD-21);
    /// áp dụng cả báo cáo tài khoản và báo cáo bài viết. Gỡ khóa thì tài khoản trở về tự khóa (BR-MOD-20).
    /// </summary>
    [Fact]
    public async Task Report_filed_before_offender_deactivates_is_still_handled_with_sanction()
    {
        var staff = await _api.Staff();
        var reporter = await _api.Member("adm-deact-rep");
        var offender = await _api.Member("adm-deact-off");
        var place = await _api.Place(reporter, $"Quán {ApiClient.Run("adm-deact")}");
        var post = (await _api.Post("/api/posts", offender.Token, new { postType = "recommend", placeId = place, content = "Bài vi phạm" })).Ok().Id;

        var userReport = (await _api.Post("/api/reports", reporter.Token, new { targetType = "user", targetId = offender.Id, reason = "Quấy rối" })).Ok().Id;
        var postReport = (await _api.Post("/api/reports", reporter.Token, new { targetType = "post", targetId = post, reason = "Spam" })).Ok().Id;

        (await _api.Post("/api/me/deactivate", offender.Token, new { cancelUpcomingBookings = false })).Ok();
        Assert.Equal("deactivated", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", offender.Id)));
        // Báo cáo mới về người đã tự khóa thì không gửi được (tài khoản bị ẩn); báo cáo gửi trước vẫn nằm trong hàng đợi.
        (await _api.Post("/api/reports", reporter.Token, new { targetType = "user", targetId = offender.Id, reason = "Lần nữa" })).Fails(404);

        var detail = (await _api.Get($"/api/admin/reports/{userReport}", staff.Token)).Ok();
        Assert.Equal("open", detail["report"].GetProperty("status").GetString());
        Assert.Equal(offender.Id.ToString(), detail["offender"].GetProperty("user").GetProperty("id").GetString());
        Assert.Equal("deactivated", detail["offender"].GetProperty("status").GetString());

        var resolved = (await _api.Post($"/api/admin/reports/{userReport}/resolve", staff.Token, new
        {
            note = "Đã xác minh",
            hideContent = false,
            sanction = new { violationTypeId = await Violation("suspend"), type = "suspend", durationDays = 3, reason = "Quấy rối" },
        })).Ok();
        Assert.Equal("resolved", resolved["report"].GetProperty("status").GetString());
        var suspension = ApiClient.SanctionId(resolved);
        Assert.Equal("suspended", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", offender.Id)));

        var postDetail = (await _api.Get($"/api/admin/reports/{postReport}", staff.Token)).Ok();
        Assert.Equal(offender.Id.ToString(), postDetail["offender"].GetProperty("user").GetProperty("id").GetString());
        (await _api.Post($"/api/admin/reports/{postReport}/resolve", staff.Token, new
        {
            note = "Đã ẩn bài",
            hideContent = true,
            sanction = new { violationTypeId = await Violation("warning"), type = "warning", reason = "Spam" },
        })).Ok();
        Assert.Equal(2, await ApiClient.Count(
            "select count(*) from user_sanctions where user_id = @u and issued_by = @staff and report_id is not null",
            ("u", offender.Id), ("staff", staff.Id)));

        (await _api.Post($"/api/admin/sanctions/{suspension}/lift", staff.Token, new { liftType = "early_lift", reason = "Đã nhắc nhở" })).Ok();
        Assert.Equal("deactivated", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", offender.Id)));
    }
}
