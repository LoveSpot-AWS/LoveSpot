using Lovespot.Business.Billing;
using Lovespot.Business.Bookings;
using Lovespot.Business.Moderation;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Locking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Lovespot.Business.Jobs;

/// <summary>
/// Việc định kỳ của actor "Hệ thống định kỳ" (SRS mục 2). Đây là quy tắc nghiệp vụ nên nằm ở lớp Business;
/// lớp API chỉ hẹn giờ gọi <see cref="IScheduledJobRunner"/>.
/// </summary>
public interface IScheduledJob
{
    string Name { get; }
    long LockKey { get; }
    TimeSpan Interval { get; }
    Task RunAsync(CancellationToken ct);
}

public interface IScheduledJobRunner
{
    /// <summary>Chạy các việc đã tới hạn. Lớp API gọi hàm này theo nhịp cố định.</summary>
    Task RunDueJobsAsync(CancellationToken ct);
}

/// <summary>
/// Mỗi việc chạy trong scope riêng, giữ khóa advisory (IExclusiveLock), nên nhiều bản API cùng chạy không làm trùng.
/// Đăng ký singleton để nhớ lần chạy gần nhất của từng việc.
/// </summary>
public sealed class ScheduledJobRunner(IServiceScopeFactory scopeFactory, ILogger<ScheduledJobRunner> logger)
    : IScheduledJobRunner
{
    private readonly Dictionary<string, DateTime> _lastRun = new();

    public async Task RunDueJobsAsync(CancellationToken ct)
    {
        IReadOnlyList<(string Name, TimeSpan Interval)> jobs;
        await using (var listScope = scopeFactory.CreateAsyncScope())
        {
            jobs = listScope.ServiceProvider.GetServices<IScheduledJob>()
                .Select(j => (j.Name, j.Interval))
                .ToList();
        }

        foreach (var (name, interval) in jobs)
        {
            var now = DateTime.UtcNow;
            if (_lastRun.TryGetValue(name, out var last) && now - last < interval)
            {
                continue;
            }

            _lastRun[name] = now;

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var job = scope.ServiceProvider.GetServices<IScheduledJob>().Single(j => j.Name == name);
                var exclusiveLock = scope.ServiceProvider.GetRequiredService<IExclusiveLock>();

                // Việc nào tạo thông báo thì đẩy realtime sau khi đã commit; việc lỗi (rollback) thì không đẩy.
                if (await exclusiveLock.TryRunAsync(job.LockKey, job.RunAsync, ct))
                {
                    await scope.ServiceProvider.GetRequiredService<INotificationDispatcher>().DispatchPendingAsync(ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Việc định kỳ {Job} lỗi", name);
            }
        }
    }
}

/// <summary>BR-BKG-09, UC-BKG-06: quá giờ hẹn mà đơn vẫn pending thì hủy bởi hệ thống và báo cho khách.</summary>
public sealed class CloseOverduePendingBookingsJob(
    BookingMaintenance maintenance, ILogger<CloseOverduePendingBookingsJob> logger) : IScheduledJob
{
    public string Name => "close-overdue-pending-bookings";
    public long LockKey => 7001;
    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public async Task RunAsync(CancellationToken ct)
    {
        var count = await maintenance.CloseOverduePendingAsync(ct);
        if (count > 0)
        {
            logger.LogInformation("{Job}: đã tự đóng {Count} đơn pending quá giờ hẹn", Name, count);
        }
    }
}

/// <summary>BR-MOD-08, UC-MOD-08: khóa có thời hạn hết hạn thì tài khoản trở lại active.</summary>
public sealed class LiftExpiredSuspensionsJob(
    ModerationMaintenance maintenance, ILogger<LiftExpiredSuspensionsJob> logger) : IScheduledJob
{
    public string Name => "lift-expired-suspensions";
    public long LockKey => 7002;
    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public async Task RunAsync(CancellationToken ct)
    {
        var count = await maintenance.ReactivateExpiredAsync(ct);
        if (count > 0)
        {
            logger.LogInformation("{Job}: {Count} tài khoản hết hạn khóa, trở lại active", Name, count);
        }
    }
}

/// <summary>BR-MOD-04, BR-MOD-14, BR-MOD-17: quét mỗi ngày, gắn cờ khách không đến nhiều lần và Shop hủy nhiều đơn.</summary>
public sealed class RaiseModerationFlagsJob(ModerationMaintenance maintenance, ILogger<RaiseModerationFlagsJob> logger) : IScheduledJob
{
    public string Name => "raise-moderation-flags";
    public long LockKey => 7005;
    public TimeSpan Interval => TimeSpan.FromDays(1);

    public async Task RunAsync(CancellationToken ct)
    {
        var count = await maintenance.RaiseFlagsAsync(ct);
        if (count > 0)
        {
            logger.LogInformation("{Job}: đã tạo {Count} cờ vào hàng đợi báo cáo", Name, count);
        }
    }
}

/// <summary>BR-AI-03, UC-AI-07: gói trả phí hết hạn thì subscription expired và tài khoản về gói Free.</summary>
/// <summary>UC-AI-07, BR-AI-03: gói trả phí quá hạn chuyển expired, người dùng về gói Free.</summary>
public sealed class ExpireSubscriptionsJob(BillingMaintenance maintenance, ILogger<ExpireSubscriptionsJob> logger) : IScheduledJob
{
    public string Name => "expire-subscriptions";
    public long LockKey => 7003;
    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public async Task RunAsync(CancellationToken ct)
    {
        var count = await maintenance.ExpireSubscriptionsAsync(ct);
        if (count > 0)
        {
            logger.LogInformation("{Job}: {Count} gói hết hạn, đã về gói Free", Name, count);
        }
    }
}

/// <summary>BR-AI-14: thanh toán chờ quá thời hạn thì hỏi lại cổng; cổng không báo thành công thì thất bại.</summary>
public sealed class FailStalePaymentsJob(BillingMaintenance maintenance, ILogger<FailStalePaymentsJob> logger) : IScheduledJob
{
    public string Name => "fail-stale-payments";
    public long LockKey => 7004;
    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public async Task RunAsync(CancellationToken ct)
    {
        var count = await maintenance.FailStalePaymentsAsync(ct);
        if (count > 0)
        {
            logger.LogInformation("{Job}: đã xử lý {Count} thanh toán chờ quá hạn", Name, count);
        }
    }
}
