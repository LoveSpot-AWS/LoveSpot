using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Báo cáo, xử phạt, kháng nghị (UC-MOD). Chuyển từ script e2e Moderation.</summary>
[Collection(ApiCollection.Name)]
public sealed class ModerationTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<int> Violation() => ApiFixture.ScalarAsync<int>("select id from violation_types order by id limit 1");

    private static Task<int> Notifications(Who who) =>
        ApiClient.Count("select count(*) from notifications where recipient_id = @u", ("u", who.Id));

    [Fact]
    public async Task BR_MOD_12_BR_MOD_16_reporter_notified_with_staff_note_and_report_is_closed()
    {
        var reporter = await _api.Member("mod-rep-a");
        var target = await _api.Member("mod-rep-b");
        var staff = await _api.Staff();

        var report = (await _api.Post("/api/reports", reporter.Token, new { targetType = "user", targetId = target.Id, reason = "Gửi lời mời liên tục" })).Ok().Id;
        (await _api.Post("/api/reports", reporter.Token, new { targetType = "user", targetId = target.Id, reason = "x" })).FailsWith("MOD_ALREADY_REPORTED");
        (await _api.Post("/api/reports", reporter.Token, new { targetType = "user", targetId = reporter.Id, reason = "x" })).FailsWith("MOD_CANNOT_REPORT_SELF");

        Assert.Equal(400, (await _api.Post($"/api/admin/reports/{report}/reject", staff.Token, new { note = "" })).Status);
        var before = await Notifications(reporter);
        (await _api.Post($"/api/admin/reports/{report}/reject", staff.Token, new { note = "Không vi phạm" })).Ok();

        Assert.Equal(before + 1, await Notifications(reporter));
        (await _api.Post($"/api/admin/reports/{report}/resolve", staff.Token, new { note = "x" })).FailsWith("MOD_REPORT_NOT_OPEN");
        var mine = (await _api.Get("/api/me/reports", reporter.Token)).Ok()["items"].EnumerateArray()
            .Single(r => r.GetProperty("id").GetString() == report);
        Assert.Equal("Không vi phạm", mine.GetProperty("resolutionNote").GetString());
    }

    /// <summary>
    /// BR-MOD-03: Staff khóa có thời hạn, chỉ Admin ban. BR-MOD-21: Staff chỉ xử phạt qua báo cáo (phạt trực tiếp bị 403
    /// MOD_REPORT_REQUIRED), Admin phạt trực tiếp được.
    /// </summary>
    [Fact]
    public async Task BR_MOD_03_staff_suspends_only_admin_bans()
    {
        var member = await _api.Member("mod-ban");
        var violation = await Violation();
        var staff = await _api.Staff();

        (await _api.Post($"/api/admin/users/{member.Id}/sanctions", staff.Token,
            new { violationTypeId = violation, type = "suspend", durationDays = 3, reason = "x" })).Fails(403, "MOD_REPORT_REQUIRED");
        (await _api.SanctionViaReport(staff, member.Id, new { violationTypeId = violation, type = "ban", reason = "x" }))
            .FailsWith("MOD_ADMIN_ONLY");
        (await _api.Post($"/api/admin/users/{member.Id}/sanctions", (await _api.Admin()).Token,
            new { violationTypeId = violation, type = "ban", reason = "x" })).Ok();

        Assert.Equal("banned", await ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", member.Id)));
    }

    /// <summary>Kháng nghị khóa có thời hạn: một kháng nghị chờ mỗi lúc, từ chối phải có lý do, tối đa 3 lần.</summary>
    [Fact]
    public async Task BR_MOD_09_BR_MOD_13_suspended_user_appeals_at_most_three_times()
    {
        var member = await _api.Member("mod-appeal");
        var staff = await _api.Staff();
        var sanction = ApiClient.SanctionId((await _api.SanctionViaReport(staff, member.Id,
            new { violationTypeId = await Violation(), type = "suspend", durationDays = 7, reason = "Quấy rối" })).Ok());

        // BR-MOD-09: vẫn đăng nhập, xem được xử phạt.
        Assert.Contains((await _api.Get("/api/me/sanctions", member.Token)).Ok().Body.EnumerateArray(), s => s.GetProperty("id").GetString() == sanction);

        for (var i = 1; i <= 3; i++)
        {
            var appeal = (await _api.Post($"/api/me/sanctions/{sanction}/appeals", member.Token, new { content = $"lần {i}" })).Ok().Id;
            if (i == 1)
            {
                (await _api.Post($"/api/me/sanctions/{sanction}/appeals", member.Token, new { content = "x" })).FailsWith("MOD_APPEAL_PENDING");
                (await _api.Post($"/api/admin/appeals/{appeal}/reject", staff.Token, new { })).FailsWith("MOD_RESPONSE_REQUIRED");
            }

            (await _api.Post($"/api/admin/appeals/{appeal}/reject", staff.Token, new { response = "Vi phạm rõ ràng" })).Ok();
        }

        (await _api.Post($"/api/me/sanctions/{sanction}/appeals", member.Token, new { content = "lần 4" })).FailsWith("MOD_APPEAL_LIMIT");
    }
}
