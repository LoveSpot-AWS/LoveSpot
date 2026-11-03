using Lovespot.Business.Jobs;

namespace Lovespot.Api.BackgroundJobs;

/// <summary>
/// Chỉ hẹn giờ: cứ 30 giây gọi lớp Business chạy các việc định kỳ đã tới hạn.
/// Nội dung việc, chu kỳ và khóa chống chạy trùng nằm ở lớp Business và Data Access.
/// </summary>
public sealed class ScheduledJobsService(IScheduledJobRunner runner, ILogger<ScheduledJobsService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Tick);
        do
        {
            try
            {
                await runner.RunDueJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi khi chạy việc định kỳ");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
