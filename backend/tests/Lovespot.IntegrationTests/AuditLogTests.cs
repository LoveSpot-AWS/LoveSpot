using System.Text.Json;
using Lovespot.Business.Jobs;
using Lovespot.DataAccess.Locking;
using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lovespot.IntegrationTests;

/// <summary>Nhật ký thay đổi (UC-ADM, BR-ADM-02..06): trigger ghi đúng người thực hiện, khóa bản ghi, lý do; khôi phục ghi action restore.</summary>
[Collection(ApiCollection.Name)]
public sealed class AuditLogTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private sealed record LogRow(long Id, string Action, string ActorType, Guid? ActorId, string? Reason, long? RestoredFrom, string? NewData);

    /// <summary>Các dòng nhật ký của một bản ghi, cũ đến mới.</summary>
    private static async Task<List<LogRow>> Logs(string table, string recordId)
    {
        await using var conn = new NpgsqlConnection(ApiFixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "select id, action, actor_type, actor_id, reason, restored_from_log_id, new_data::text from audit_logs "
            + "where table_name = @t and record_id = @r order by id", conn);
        cmd.Parameters.AddWithValue("t", table);
        cmd.Parameters.AddWithValue("r", recordId);
        var rows = new List<LogRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new LogRow(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetGuid(3), reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetInt64(5), reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return rows;
    }

    [Fact]
    public async Task BR_ADM_02_BR_ADM_03_member_change_logged_with_user_actor_and_record_id()
    {
        var member = await _api.Member("audit-member");

        (await _api.Patch("/api/me/profile", member.Token, new { bio = "Thích cà phê" })).Ok();

        var log = (await Logs("users", member.Id.ToString())).Last();
        Assert.Equal(("update", "user", member.Id, (string?)null), (log.Action, log.ActorType, log.ActorId, log.Reason));
        Assert.Equal("Thích cà phê", JsonDocument.Parse(log.NewData!).RootElement.GetProperty("bio").GetString());
    }

    /// <summary>Việc định kỳ tự đóng đơn pending quá giờ (BR-BKG-09) ghi người thực hiện là hệ thống.</summary>
    [Fact]
    public async Task BR_ADM_03_BR_BKG_09_scheduled_job_logged_as_system()
    {
        var a = await _api.Member("audit-job");
        var (_, shopId, _) = await _api.Shop("audit-job-s");
        var booking = (await _api.Post("/api/bookings", a.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 })).Ok().Id;
        await ApiFixture.ExecuteAsync("update bookings set booking_time = now() - interval '1 minute' where id = @id", ("id", Guid.Parse(booking)));

        // Chạy như ScheduledJobRunner: trong khóa advisory, có transaction và commit.
        using (var scope = fixture.Services.CreateScope())
        {
            var job = scope.ServiceProvider.GetServices<IScheduledJob>().Single(j => j.Name == "close-overdue-pending-bookings");
            Assert.True(await scope.ServiceProvider.GetRequiredService<IExclusiveLock>().TryRunAsync(job.LockKey, job.RunAsync, CancellationToken.None));
        }

        var r = (await _api.Get($"/api/bookings/{booking}", a.Token)).Ok();
        Assert.Equal(("cancelled", "system"), (r["status"].GetString(), r["cancelledBy"].GetString()));
        var log = (await Logs("bookings", booking)).Last();
        Assert.Equal(("update", "system", (Guid?)null), (log.Action, log.ActorType, log.ActorId));
    }

    /// <summary>
    /// Admin đổi tham số kèm lý do: nhật ký có khóa là key, người thực hiện, lý do. Khôi phục bản trước: giá trị cũ trở lại, dòng
    /// nhật ký mới có action restore, restored_from_log_id và lý do khôi phục. Thiếu lý do thì không khôi phục.
    /// </summary>
    [Fact]
    public async Task BR_ADM_02_BR_ADM_06_admin_change_with_reason_then_restore_logs_restore_action()
    {
        const string key = "moderation.no_show_window_days";
        var admin = await _api.Admin();
        var original = (await _api.Get("/api/admin/settings", admin.Token)).Ok().Body.EnumerateArray()
            .Single(s => s.GetProperty("key").GetString() == key).GetProperty("value").GetInt32();
        var changed = original == 60 ? 61 : 60;

        (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = changed, reason = "Thử nhật ký" })).Ok();
        var update = (await Logs("system_settings", key)).Last();
        Assert.Equal(("update", "user", admin.Id, "Thử nhật ký"), (update.Action, update.ActorType, update.ActorId, update.Reason));

        var plan = (await _api.Post($"/api/admin/audit-logs/{update.Id}/restore/preview", admin.Token, new { })).Ok();
        Assert.True(plan["canExecute"].GetBoolean(), plan.Body.ToString());
        var version = plan["planVersion"].GetString();
        Assert.Equal(400, (await _api.Post($"/api/admin/audit-logs/{update.Id}/restore", admin.Token, new { reason = " ", planVersion = version })).Status);
        (await _api.Post($"/api/admin/audit-logs/{update.Id}/restore", admin.Token, new { reason = "Trả lại giá trị cũ", planVersion = version })).Ok();

        var restore = (await Logs("system_settings", key)).Last();
        Assert.Equal(("restore", "user", admin.Id, "Trả lại giá trị cũ", (long?)update.Id),
            (restore.Action, restore.ActorType, restore.ActorId, restore.Reason, restore.RestoredFrom));
        Assert.Equal(original, await ApiFixture.ScalarAsync<int>("select (value #>> '{}')::int from system_settings where key = @k", ("k", key)));
    }

    /// <summary>Không ai sửa, xóa được nhật ký, kể cả bằng SQL trực tiếp.</summary>
    [Fact]
    public async Task BR_ADM_04_audit_logs_are_append_only()
    {
        var id = await ApiFixture.ScalarAsync<long>("select max(id) from audit_logs");

        var update = await Assert.ThrowsAsync<PostgresException>(() => ApiFixture.ExecuteAsync("update audit_logs set reason = 'x' where id = @id", ("id", id)));
        var delete = await Assert.ThrowsAsync<PostgresException>(() => ApiFixture.ExecuteAsync("delete from audit_logs where id = @id", ("id", id)));

        Assert.Contains("BR-ADM-04", update.MessageText);
        Assert.Contains("BR-ADM-04", delete.MessageText);
    }

    /// <summary>Chỉ Admin xem và khôi phục nhật ký.</summary>
    [Fact]
    public async Task BR_ADM_05_only_admin_reads_audit_logs()
    {
        Assert.Equal(403, (await _api.Get("/api/admin/audit-logs", (await _api.Staff()).Token)).Status);
        Assert.Equal(403, (await _api.Get("/api/admin/audit-logs", (await _api.Member("audit-ro")).Token)).Status);
        (await _api.Get("/api/admin/audit-logs?table=system_settings", (await _api.Admin()).Token)).Ok();
    }
}
