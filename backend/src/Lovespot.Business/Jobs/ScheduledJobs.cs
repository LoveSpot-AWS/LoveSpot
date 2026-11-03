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

                await exclusiveLock.TryRunAsync(job.LockKey, job.RunAsync, ct);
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
public sealed class CloseOverduePendingBookingsJob(ILogger<CloseOverduePendingBookingsJob> logger) : IScheduledJob
{
    public string Name => "close-overdue-pending-bookings";
    public long LockKey => 7001;
    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public Task RunAsync(CancellationToken ct)
    {
        // TODO(Bookings): qua IBookingRepository, lấy đơn pending có booking_time < now,
        // đặt cancelled, cancelled_by = system, cancelled_at = now; tạo thông báo booking_update cho khách.
        logger.LogDebug("{Job}: chưa cài đặt", Name);
        return Task.CompletedTask;
    }
}

/// <summary>BR-MOD-08, UC-MOD-08: khóa có thời hạn hết hạn thì tài khoản trở lại active.</summary>
public sealed class LiftExpiredSuspensionsJob(ILogger<LiftExpiredSuspensionsJob> logger) : IScheduledJob
{
    public string Name => "lift-expired-suspensions";
    public long LockKey => 7002;
    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public Task RunAsync(CancellationToken ct)
    {
        // TODO(Moderation): người dùng suspended mà không còn user_sanctions loại suspend còn hiệu lực
        // (end_at > now và lifted_at rỗng) thì đặt lại status = active.
        logger.LogDebug("{Job}: chưa cài đặt", Name);
        return Task.CompletedTask;
    }
}

/// <summary>BR-AI-03, UC-AI-07: gói trả phí hết hạn thì subscription expired và tài khoản về gói Free.</summary>
public sealed class ExpireSubscriptionsJob(ILogger<ExpireSubscriptionsJob> logger) : IScheduledJob
{
    public string Name => "expire-subscriptions";
    public long LockKey => 7003;
    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public Task RunAsync(CancellationToken ct)
    {
        // TODO(Billing): subscriptions active có end_at < now → expired; tạo subscription gói Free cho người dùng đó.
        logger.LogDebug("{Job}: chưa cài đặt", Name);
        return Task.CompletedTask;
    }
}
