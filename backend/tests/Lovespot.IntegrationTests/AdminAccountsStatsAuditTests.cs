using System.Text.Json;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// Web quản trị, màn Tài khoản và Staff (UC-ADM-01), Thống kê (UC-ADM-02), Nhật ký (UC-ADM-03): chỉ Admin; quy tắc BR-ADM-13 và
/// số liệu BR-ADM-14.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdminAccountsStatsAuditTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static readonly Guid AdminId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid StaffId = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private static async Task<string?> Status(Guid id) => await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", id));

    /// <summary>
    /// UC-ADM-01, BR-ADM-13: chỉ Admin tìm và xem tài khoản; tạo Staff (Cognito gửi mật khẩu tạm), trùng email thì báo lỗi; sửa
    /// tên; vô hiệu thì Staff không tự mở bằng cách đăng nhập; mở lại. Admin không sửa, vô hiệu Admin khác hay chính mình, và chỉ
    /// thao tác trên Staff.
    /// </summary>
    [Fact]
    public async Task BR_ADM_13_admin_manages_staff_only()
    {
        var admin = await _api.Admin();
        var staff = await _api.Staff();
        var member = await _api.Member("adm-acc-m");

        (await _api.Get("/api/admin/users", staff.Token)).Fails(403);
        (await _api.Post("/api/admin/staff", staff.Token, new { email = "x@test.lovespot", fullName = "X" })).Fails(403);

        var found = (await _api.Get($"/api/admin/users?q={Uri.EscapeDataString(member.Email)}", admin.Token)).Ok()["items"].EnumerateArray().ToList();
        Assert.Single(found);
        Assert.Equal("member", found[0].GetProperty("role").GetString());
        var detail = (await _api.Get($"/api/admin/users/{member.Id}", admin.Token)).Ok();
        Assert.Equal("active", detail["status"].GetString());
        Assert.Equal(0, detail["violationCount"].GetInt32());

        var email = $"{ApiClient.Run("staff-new")}@test.lovespot";
        var created = (await _api.Post("/api/admin/staff", admin.Token, new { email, fullName = "Nhân viên Mới" })).Ok();
        var newStaff = Guid.Parse(created.Id);
        Assert.Equal("staff", created["role"].GetString());
        Assert.Equal("active", created["status"].GetString());
        (await _api.Post("/api/admin/staff", admin.Token, new { email, fullName = "Trùng" })).Fails(409);

        Assert.Equal("Nhân viên Đổi Tên",
            (await _api.Patch($"/api/admin/staff/{newStaff}", admin.Token, new { fullName = "Nhân viên Đổi Tên" })).Ok()["fullName"].GetString());

        (await _api.Post($"/api/admin/staff/{newStaff}/disable", admin.Token)).Ok();
        Assert.Equal("deactivated", await Status(newStaff));
        // BR-ADM-13: Staff bị vô hiệu không tự mở bằng cách đăng nhập (khác BR-ACC-08).
        var token = await _api.Token(created["cognitoSub"].GetString()!, email);
        await _api.Post("/api/me/sign-in", token);
        Assert.Equal("deactivated", await Status(newStaff));
        (await _api.Post($"/api/admin/staff/{newStaff}/enable", admin.Token)).Ok();
        Assert.Equal("active", await Status(newStaff));

        // Chỉ thao tác trên Staff; Admin khác và chính mình thì không.
        (await _api.Post($"/api/admin/staff/{member.Id}/disable", admin.Token)).FailsWith("ADM_NOT_STAFF");
        (await _api.Patch($"/api/admin/staff/{member.Id}", admin.Token, new { fullName = "Đổi" })).FailsWith("ADM_NOT_STAFF");
        (await _api.Post($"/api/admin/staff/{AdminId}/disable", admin.Token)).FailsWith("ADM_ADMIN_PROTECTED");
        (await _api.Patch($"/api/admin/staff/{AdminId}", admin.Token, new { fullName = "Đổi" })).FailsWith("ADM_ADMIN_PROTECTED");
        Assert.Equal("active", await Status(AdminId));
        Assert.Equal("active", await Status(StaffId));
    }

    /// <summary>
    /// BR-ADM-14: thống kê tách lần gọi AI thành công, lần trả gợi ý dự phòng (đếm theo fallback_reason) và lần lỗi; chuỗi theo
    /// ngày cho ai_success, ai_fallback. Ngày tính theo giờ Việt Nam. Chỉ Admin.
    /// </summary>
    [Fact]
    public async Task BR_ADM_14_stats_split_ai_success_and_fallback_by_reason()
    {
        var admin = await _api.Admin();
        // Một ngày riêng trong quá khứ để không lẫn với dữ liệu test khác: 15/01/2020 và 16/01/2020 (giờ Việt Nam).
        async Task Ai(string at, string? response) => await ApiFixture.ExecuteAsync(
            "insert into ai_requests (id, client_ip_hash, type, prompt, response, created_at) values (gen_random_uuid(), 'stats-test', 'place', '{}', @r::jsonb, @at::timestamptz)",
            ("r", (object?)response ?? DBNull.Value), ("at", at));
        await ApiFixture.ExecuteAsync("delete from ai_requests where created_at >= '2020-01-14' and created_at < '2020-01-18'");
        await Ai("2020-01-15T02:00:00Z", """{"places":[],"fallback":false}""");
        await Ai("2020-01-15T03:00:00Z", """{"places":[]}""");
        await Ai("2020-01-15T04:00:00Z", """{"places":[],"fallback":true,"fallback_reason":"llm_rate_limited"}""");
        await Ai("2020-01-15T05:00:00Z", """{"places":[],"fallback":true,"fallback_reason":"llm_rate_limited"}""");
        await Ai("2020-01-15T06:00:00Z", """{"places":[],"fallback":true,"fallback_reason":"llm_truncated"}""");
        await Ai("2020-01-15T07:00:00Z", null);
        // 23:30 UTC ngày 15 là 06:30 ngày 16 giờ Việt Nam.
        await Ai("2020-01-15T23:30:00Z", """{"places":[],"fallback":true,"fallback_reason":"llm_timeout"}""");

        (await _api.Get("/api/admin/stats/overview?from=2020-01-15&to=2020-01-15", (await _api.Staff()).Token)).Fails(403);
        var day = (await _api.Get("/api/admin/stats/overview?from=2020-01-15&to=2020-01-15", admin.Token)).Ok();
        Assert.Equal(2, day["aiSuccess"].GetInt64());
        Assert.Equal(3, day["aiFallback"].GetInt64());
        Assert.Equal(1, day["aiFailed"].GetInt64());
        Assert.Equal(5, day["aiRequests"].GetInt64());
        var reasons = day["aiFallbackByReason"].EnumerateArray().ToDictionary(r => r.GetProperty("key").GetString()!, r => r.GetProperty("count").GetInt64());
        Assert.Equal(new Dictionary<string, long> { ["llm_rate_limited"] = 2, ["llm_truncated"] = 1 }, reasons);

        var fallbackSeries = (await _api.Get("/api/admin/stats/series?metric=ai_fallback&from=2020-01-15&to=2020-01-16", admin.Token)).Ok();
        var points = fallbackSeries["points"].EnumerateArray().Select(p => p.GetProperty("value").GetInt64()).ToList();
        Assert.Equal([3L, 1L], points);
        var successSeries = (await _api.Get("/api/admin/stats/series?metric=ai_success&from=2020-01-15&to=2020-01-16", admin.Token)).Ok();
        Assert.Equal([2L, 0L], successSeries["points"].EnumerateArray().Select(p => p.GetProperty("value").GetInt64()).ToList());
        (await _api.Get("/api/admin/stats/series?metric=khong_co&from=2020-01-15&to=2020-01-16", admin.Token)).Fails(400);
    }

    /// <summary>
    /// UC-ADM-03, BR-ADM-02, BR-ADM-03: nhật ký lọc theo bảng, người thực hiện, hành động, khoảng ngày; có tên người thực hiện để
    /// Admin đọc; chi tiết có dữ liệu trước, sau và các cột đổi. Chỉ Admin (BR-ADM-05).
    /// </summary>
    [Fact]
    public async Task UC_ADM_03_audit_log_filters_and_actor_name()
    {
        var admin = await _api.Admin();
        var key = "social.trash_retention_days";
        var from = DateTime.UtcNow.AddMinutes(-1).ToString("O");
        (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 31, reason = "Thử nhật ký" })).Ok();
        (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 30, reason = "Trả lại" })).Ok();

        (await _api.Get("/api/admin/audit-logs", (await _api.Staff()).Token)).Fails(403);
        var list = (await _api.Get(
            $"/api/admin/audit-logs?table=system_settings&recordId={key}&action=update&actorId={AdminId}&from={Uri.EscapeDataString(from)}&pageSize=10",
            admin.Token)).Ok();
        var items = list["items"].EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.All(items, i =>
        {
            Assert.Equal("system_settings", i.GetProperty("table").GetString());
            Assert.Equal("update", i.GetProperty("action").GetString());
            Assert.Equal(AdminId.ToString(), i.GetProperty("actorId").GetString());
            Assert.False(string.IsNullOrEmpty(i.GetProperty("actorName").GetString()));
        });
        Assert.Equal("Trả lại", items[0].GetProperty("reason").GetString());  // mới nhất trước
        Assert.Contains("value", items[0].GetProperty("changedColumns").EnumerateArray().Select(c => c.GetString()));

        var detail = (await _api.Get($"/api/admin/audit-logs/{items[1].GetProperty("id").GetInt64()}", admin.Token)).Ok();
        Assert.Equal(31, detail["newData"].GetProperty("value").GetInt32());
        Assert.Equal(detail["actorName"].GetString(), items[1].GetProperty("actorName").GetString());
        Assert.True(detail["restorable"].GetBoolean());

        var none = (await _api.Get($"/api/admin/audit-logs?table=system_settings&recordId={key}&action=delete", admin.Token)).Ok();
        Assert.Empty(none["items"].EnumerateArray());
    }
}
