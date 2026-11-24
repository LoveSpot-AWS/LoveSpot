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

        var suspend = (await _api.Post($"/api/admin/users/{suspended.Id}/sanctions", staff.Token,
            new { violationTypeId = await Violation("suspend"), type = "suspend", durationDays = 7, reason = "Quấy rối" })).Ok().Id;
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
        Assert.Equal("accepted", (await FindAppeal(staff, suspendAppeal)).GetProperty("status").GetString());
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
    /// UC-MOD-05, BR-MOD-07: gỡ sớm bắt buộc lý do, ghi người gỡ và thời điểm, giữ quyết định gốc; Staff không gỡ được ban (chỉ
    /// Admin). Lần gỡ được ghi nhật ký với người thực hiện là Staff (BR-ADM-02, BR-ADM-03).
    /// </summary>
    [Fact]
    public async Task UC_MOD_05_lift_requires_reason_keeps_decision_and_is_audited()
    {
        var staff = await _api.Staff();
        var admin = await _api.Admin();
        var member = await _api.Member("adm-lift");
        var suspend = (await _api.Post($"/api/admin/users/{member.Id}/sanctions", staff.Token,
            new { violationTypeId = await Violation("suspend"), type = "suspend", durationDays = 3, reason = "Spam" })).Ok().Id;

        (await _api.Post($"/api/admin/sanctions/{suspend}/lift", staff.Token, new { reason = " " })).Fails(400, "VALIDATION_FAILED");
        var lifted = (await _api.Post($"/api/admin/sanctions/{suspend}/lift", staff.Token, new { reason = "Xử nhầm người" })).Ok();
        Assert.Equal("Xử nhầm người", lifted["liftReason"].GetString());
        Assert.Equal("Spam", lifted["reason"].GetString());
        Assert.False(lifted["inEffect"].GetBoolean());
        (await _api.Post($"/api/admin/sanctions/{suspend}/lift", staff.Token, new { reason = "Lần nữa" })).FailsWith("MOD_ALREADY_LIFTED");

        Assert.Equal(1, await ApiClient.Count(
            """
            select count(*) from audit_logs
            where table_name = 'user_sanctions' and record_id = @id and action = 'update'
              and actor_type = 'user' and actor_id = @staff and new_data->>'lift_reason' = 'Xử nhầm người'
            """,
            ("id", suspend), ("staff", staff.Id)));

        var other = await _api.Member("adm-lift-ban");
        var ban = (await _api.Post($"/api/admin/users/{other.Id}/sanctions", admin.Token,
            new { violationTypeId = await Violation("ban"), type = "ban", reason = "Lừa đảo" })).Ok().Id;
        (await _api.Post($"/api/admin/sanctions/{ban}/lift", staff.Token, new { reason = "x" })).FailsWith("MOD_ADMIN_ONLY");
        (await _api.Post($"/api/admin/sanctions/{ban}/lift", admin.Token, new { reason = "Đã xác minh lại" })).Ok();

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

        (await _api.Post($"/api/admin/users/{target.Id}/sanctions", staff.Token,
            new { violationTypeId = await Violation("warning"), type = "warning", reason = "Lần trước" })).Ok();
        var userReport = (await _api.Post("/api/reports", reporter.Token, new { targetType = "user", targetId = target.Id, reason = "Quấy rối" })).Ok().Id;
        var detail = (await _api.Get($"/api/admin/reports/{userReport}", staff.Token)).Ok();
        Assert.Equal(1, detail["offender"].GetProperty("violationCount").GetInt32());
        Assert.Empty(detail["sanctions"].EnumerateArray());  // xử phạt ra từ chính báo cáo này; lịch sử ở /users/{id}/sanctions
        (await _api.Post($"/api/admin/reports/{userReport}/reject", staff.Token, new { note = "Không đủ căn cứ" })).Ok();
        (await _api.Post($"/api/admin/reports/{userReport}/reject", staff.Token, new { note = "Lần nữa" })).FailsWith("MOD_REPORT_NOT_OPEN");
    }
}
