using Lovespot.Business.Jobs;
using Lovespot.DataAccess.Locking;
using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Lovespot.IntegrationTests;

/// <summary>
/// Việc định kỳ (actor "Hệ thống định kỳ"): chạy như ScheduledJobRunner, trong khóa advisory có transaction. Không test việc của
/// Billing (đang tắt bán gói).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class JobTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private const string CloseOverdue = "close-overdue-pending-bookings";
    private const string LiftSuspensions = "lift-expired-suspensions";

    /// <summary>Chạy một việc như ScheduledJobRunner; false khi bản khác đang giữ khóa.</summary>
    private async Task<bool> Run(string name)
    {
        using var scope = fixture.Services.CreateScope();
        var job = scope.ServiceProvider.GetServices<IScheduledJob>().Single(j => j.Name == name);
        return await scope.ServiceProvider.GetRequiredService<IExclusiveLock>().TryRunAsync(job.LockKey, job.RunAsync, CancellationToken.None);
    }

    private static long Key(string name) => name == CloseOverdue ? 7001 : 7002;

    private async Task<(Who Member, Who Owner, Guid Booking)> OverdueBooking(string name)
    {
        var m = await _api.Member(name);
        var (owner, shopId, _) = await _api.Shop(name + "-s");
        var id = Guid.Parse((await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 })).Ok().Id);
        await ApiFixture.ExecuteAsync("update bookings set booking_time = now() - interval '1 minute' where id = @id", ("id", id));
        return (m, owner, id);
    }

    private static Task<string?> BookingStatus(Guid id) =>
        ApiFixture.ScalarAsync<string>("select status from bookings where id = @id", ("id", id));

    private static Task<int> BookingNotifications(Who who) =>
        ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'booking_update'", ("u", who.Id));

    private static Task<string?> UserStatus(Who who) =>
        ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", who.Id));

    /// <summary>Khóa có thời hạn của <paramref name="who"/>, rồi lùi thời hạn về quá khứ như đã hết hạn.</summary>
    private async Task<Guid> ExpiredSuspension(Who who)
    {
        var violation = await ApiFixture.ScalarAsync<int>("select id from violation_types order by id limit 1");
        var id = Guid.Parse((await _api.Post($"/api/admin/users/{who.Id}/sanctions", (await _api.Admin()).Token,
            new { violationTypeId = violation, type = "suspend", durationDays = 7, reason = "Quấy rối" })).Ok().Id);
        await ApiFixture.ExecuteAsync(
            "update user_sanctions set start_at = now() - interval '8 days', end_at = now() - interval '1 minute' where id = @id", ("id", id));
        return id;
    }

    // ---------- Tự đóng đơn quá giờ ----------

    /// <summary>BR-BKG-09: đơn pending quá giờ hẹn bị hệ thống hủy, khách nhận thông báo; đơn chưa tới giờ và đơn đã xác nhận giữ nguyên.</summary>
    [Fact]
    public async Task BR_BKG_09_overdue_pending_closed_by_system_others_untouched()
    {
        var (m, _, overdue) = await OverdueBooking("job-close");
        var (_, shopId, _) = await _api.Shop("job-close-s2");
        var future = Guid.Parse((await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 })).Ok().Id);
        var (_, _, confirmed) = await OverdueBooking("job-close-c");
        await ApiFixture.ExecuteAsync("update bookings set status = 'confirmed', confirmed_at = now() - interval '2 hours' where id = @id", ("id", confirmed));
        var before = await BookingNotifications(m);

        Assert.True(await Run(CloseOverdue));

        Assert.Equal(("cancelled", "pending", "confirmed"), (await BookingStatus(overdue), await BookingStatus(future), await BookingStatus(confirmed)));
        Assert.Equal("system", await ApiFixture.ScalarAsync<string>("select cancelled_by from bookings where id = @id", ("id", overdue)));
        Assert.Equal(before + 1, await BookingNotifications(m));
        Assert.Equal("system", await ApiFixture.ScalarAsync<string>(
            "select actor_type from audit_logs where table_name = 'bookings' and record_id = @r order by id desc limit 1", ("r", overdue.ToString())));
    }

    /// <summary>Bản khác đang giữ khóa thì việc không chạy; hai bản chạy cùng lúc không xử lý trùng (một lần hủy, một thông báo).</summary>
    [Fact]
    public async Task Jobs_two_instances_do_not_process_twice()
    {
        var (m, _, id) = await OverdueBooking("job-lock");
        var before = await BookingNotifications(m);

        await using (var conn = new NpgsqlConnection(ApiFixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            await using (var hold = new NpgsqlCommand($"select pg_advisory_xact_lock({Key(CloseOverdue)})", conn, tx))
            {
                await hold.ExecuteNonQueryAsync();
            }

            Assert.False(await Run(CloseOverdue));
            Assert.Equal("pending", await BookingStatus(id));
        }

        var runs = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Run(CloseOverdue)));

        Assert.Contains(true, runs);
        Assert.Equal("cancelled", await BookingStatus(id));
        Assert.Equal(before + 1, await BookingNotifications(m));
        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from audit_logs where table_name = 'bookings' and record_id = @r and new_data ->> 'status' = 'cancelled'", ("r", id.ToString())));
    }

    /// <summary>
    /// Việc lỗi giữa chừng thì hủy toàn bộ: không đơn nào bị đổi, không thông báo nào được tạo. ScheduledJobRunner ghi log lỗi,
    /// không văng ra ngoài, lần chạy sau làm lại được. Lỗi được tạo bằng trigger tạm trên database test.
    /// </summary>
    [Fact]
    public async Task Jobs_failure_midway_rolls_back_everything()
    {
        var (m1, _, first) = await OverdueBooking("job-fail-1");
        var (m2, _, second) = await OverdueBooking("job-fail-2");
        var before = (await BookingNotifications(m1), await BookingNotifications(m2));
        await ApiFixture.ExecuteAsync($"""
            create function test_fail_booking() returns trigger language plpgsql as $$
            begin
                if new.id = '{second}' then raise exception 'lỗi giả lập giữa chừng'; end if;
                return new;
            end $$;
            create trigger test_fail_booking before update on bookings for each row execute function test_fail_booking();
            """);
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => Run(CloseOverdue));
            Assert.Equal(("pending", "pending"), (await BookingStatus(first), await BookingStatus(second)));
            Assert.Equal(before, (await BookingNotifications(m1), await BookingNotifications(m2)));

            var runner = new ScheduledJobRunner(fixture.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<ScheduledJobRunner>.Instance);
            await runner.RunDueJobsAsync(CancellationToken.None);
            Assert.Equal(("pending", "pending"), (await BookingStatus(first), await BookingStatus(second)));
        }
        finally
        {
            await ApiFixture.ExecuteAsync("drop trigger test_fail_booking on bookings; drop function test_fail_booking();");
        }

        Assert.True(await Run(CloseOverdue));
        Assert.Equal(("cancelled", "cancelled"), (await BookingStatus(first), await BookingStatus(second)));
    }

    /// <summary>ScheduledJobRunner chạy việc đã tới hạn rồi bỏ qua việc chưa tới hạn ở lần gọi ngay sau đó.</summary>
    [Fact]
    public async Task Job_runner_runs_due_jobs_and_skips_until_interval_passes()
    {
        var runner = new ScheduledJobRunner(fixture.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<ScheduledJobRunner>.Instance);
        var (_, _, first) = await OverdueBooking("job-runner-1");

        await runner.RunDueJobsAsync(CancellationToken.None);
        Assert.Equal("cancelled", await BookingStatus(first));

        var (_, _, second) = await OverdueBooking("job-runner-2");
        await runner.RunDueJobsAsync(CancellationToken.None);
        Assert.Equal("pending", await BookingStatus(second));
        Assert.True(await Run(CloseOverdue));
    }

    // ---------- Tự mở khóa hết hạn ----------

    /// <summary>BR-MOD-08: khóa có thời hạn hết hạn thì về active, nhật ký ghi người thực hiện là hệ thống; khóa chưa hết hạn giữ nguyên.</summary>
    [Fact]
    public async Task BR_MOD_08_expired_suspension_lifted_by_system()
    {
        var expired = await _api.Member("job-lift");
        var still = await _api.Member("job-lift-still");
        await ExpiredSuspension(expired);
        (await _api.Post($"/api/admin/users/{still.Id}/sanctions", (await _api.Admin()).Token, new
        {
            violationTypeId = await ApiFixture.ScalarAsync<int>("select id from violation_types order by id limit 1"),
            type = "suspend", durationDays = 7, reason = "Quấy rối",
        })).Ok();

        Assert.True(await Run(LiftSuspensions));

        Assert.Equal(("active", "suspended"), (await UserStatus(expired), await UserStatus(still)));
        Assert.Equal("system", await ApiFixture.ScalarAsync<string>(
            "select actor_type from audit_logs where table_name = 'users' and record_id = @r and new_data ->> 'status' = 'active' order by id desc limit 1",
            ("r", expired.Id.ToString())));
        (await _api.Get("/api/matches", expired.Token)).Ok();
    }

    /// <summary>BR-MOD-20: đã tự khóa trước khi bị khóa thì hết hạn khóa về deactivated, không về active.</summary>
    [Fact]
    public async Task BR_MOD_20_deactivated_then_suspended_returns_to_deactivated()
    {
        var m = await _api.Member("job-deact");
        (await _api.Post("/api/me/deactivate", m.Token, new { cancelUpcomingBookings = false })).Ok();
        await ExpiredSuspension(m);
        Assert.Equal("suspended", await UserStatus(m));

        Assert.True(await Run(LiftSuspensions));

        Assert.Equal("deactivated", await UserStatus(m));
    }

    /// <summary>BR-MOD-08: còn một khóa khác đang hiệu lực, hoặc đang bị ban, thì không mở.</summary>
    [Fact]
    public async Task BR_MOD_08_other_lock_or_ban_still_in_effect_keeps_account_locked()
    {
        var twoLocks = await _api.Member("job-two");
        await ExpiredSuspension(twoLocks);
        (await _api.Post($"/api/admin/users/{twoLocks.Id}/sanctions", (await _api.Admin()).Token, new
        {
            violationTypeId = await ApiFixture.ScalarAsync<int>("select id from violation_types order by id limit 1"),
            type = "suspend", durationDays = 3, reason = "Tái phạm",
        })).Ok();
        var banned = await _api.Member("job-ban");
        await ExpiredSuspension(banned);
        (await _api.Post($"/api/admin/users/{banned.Id}/sanctions", (await _api.Admin()).Token, new
        {
            violationTypeId = await ApiFixture.ScalarAsync<int>("select id from violation_types order by id limit 1"),
            type = "ban", reason = "Lừa đảo",
        })).Ok();

        Assert.True(await Run(LiftSuspensions));

        Assert.Equal(("suspended", "banned"), (await UserStatus(twoLocks), await UserStatus(banned)));
    }
}
