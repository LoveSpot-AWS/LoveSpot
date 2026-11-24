using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Admin;

/// <param name="From">Ngày bắt đầu (giờ Việt Nam), tính cả ngày này. Mặc định 29 ngày trước hôm nay.</param>
/// <param name="To">Ngày kết thúc (giờ Việt Nam), tính cả ngày này. Mặc định hôm nay.</param>
public sealed record StatsQuery(DateOnly? From, DateOnly? To);

/// <param name="Metric">new_users, new_couples, new_posts, bookings, reports, revenue, ai_requests, ai_success, ai_fallback.</param>
public sealed record StatsSeriesQuery(string? Metric, DateOnly? From, DateOnly? To);

public sealed record CountDto(string Key, long Count);

/// <param name="Net">Doanh thu gói = thanh toán thành công trừ hoàn tiền (BR-ADM-14), đơn vị đồng.</param>
public sealed record RevenueDto(long Gross, long Refunded, long Net);

/// <param name="NewUsers">Khóa "vai trò/trạng thái hiện tại", ví dụ "member/active".</param>
/// <param name="Bookings">Đơn tạo trong khoảng, theo trạng thái hiện tại.</param>
/// <param name="Reports">Khóa "nguồn/trạng thái", ví dụ "system/open".</param>
/// <param name="ActiveSubscriptions">Số gói đang hiệu lực lúc xem, theo tên gói (không theo khoảng thời gian).</param>
/// <param name="AiRequests">Lần gọi AI có kết quả (gồm cả gợi ý dự phòng), không tính lần lỗi.</param>
/// <param name="AiSuccess">BR-ADM-14: lần gọi AI thành công (mô hình ngôn ngữ trả kết quả).</param>
/// <param name="AiFallback">BR-ADM-14: lần trả gợi ý dự phòng (BR-AI-15).</param>
/// <param name="AiFallbackByReason">Lần trả gợi ý dự phòng theo fallback_reason (ví dụ llm_rate_limited, llm_truncated).</param>
/// <param name="AiFailed">Lần gọi AI lỗi, người dùng nhận báo lỗi (BR-AI-15).</param>
public sealed record StatsOverviewDto(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<CountDto> NewUsers,
    long NewCouples,
    long NewPosts,
    IReadOnlyList<CountDto> Bookings,
    IReadOnlyList<CountDto> Reports,
    RevenueDto Revenue,
    IReadOnlyList<CountDto> ActiveSubscriptions,
    long AiRequests,
    long AiSuccess,
    long AiFallback,
    IReadOnlyList<CountDto> AiFallbackByReason,
    long AiFailed);

public sealed record DailyValueDto(DateOnly Day, long Value);

/// <summary>Mọi ngày trong khoảng đều có mặt, ngày không có số liệu là 0.</summary>
public sealed record StatsSeriesDto(string Metric, DateOnly From, DateOnly To, IReadOnlyList<DailyValueDto> Points);

public static class StatsRange
{
    public const int MaxDays = 366;

    public static readonly IReadOnlyDictionary<string, StatMetric> Metrics = new Dictionary<string, StatMetric>
    {
        ["new_users"] = StatMetric.NewUsers,
        ["new_couples"] = StatMetric.NewCouples,
        ["new_posts"] = StatMetric.NewPosts,
        ["bookings"] = StatMetric.Bookings,
        ["reports"] = StatMetric.Reports,
        ["revenue"] = StatMetric.Revenue,
        ["ai_requests"] = StatMetric.AiRequests,
        ["ai_success"] = StatMetric.AiSuccess,
        ["ai_fallback"] = StatMetric.AiFallback,
    };

    public static (DateOnly From, DateOnly To) Resolve(DateOnly? from, DateOnly? to, DateOnly today)
    {
        var end = to ?? today;
        return (from ?? end.AddDays(-29), end);
    }

    /// <summary>Lấp các ngày không có số liệu bằng 0.</summary>
    public static IReadOnlyList<DailyValueDto> Fill(DateOnly from, DateOnly to, IReadOnlyList<DailyRow> rows)
    {
        var map = rows.ToDictionary(r => r.Day, r => r.Value);
        var points = new List<DailyValueDto>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            points.Add(new DailyValueDto(d, map.GetValueOrDefault(d)));
        }

        return points;
    }
}

public sealed class StatsQueryValidator : AbstractValidator<StatsQuery>
{
    public StatsQueryValidator()
    {
        RuleFor(x => x).Must(q => q.From is null || q.To is null || (q.From <= q.To && q.To.Value.DayNumber - q.From.Value.DayNumber < StatsRange.MaxDays))
            .WithMessage($"Khoảng thời gian không hợp lệ (from ≤ to, tối đa {StatsRange.MaxDays} ngày).");
    }
}

public sealed class StatsSeriesQueryValidator : AbstractValidator<StatsSeriesQuery>
{
    public StatsSeriesQueryValidator()
    {
        RuleFor(x => x.Metric).Must(m => m is not null && StatsRange.Metrics.ContainsKey(m))
            .WithMessage("Chỉ số không hợp lệ: " + string.Join(", ", StatsRange.Metrics.Keys) + ".");
        RuleFor(x => x).Must(q => q.From is null || q.To is null || (q.From <= q.To && q.To.Value.DayNumber - q.From.Value.DayNumber < StatsRange.MaxDays))
            .WithMessage($"Khoảng thời gian không hợp lệ (from ≤ to, tối đa {StatsRange.MaxDays} ngày).");
    }
}

public interface IStatsService
{
    Task<StatsOverviewDto> OverviewAsync(StatsQuery query, CancellationToken ct);
    Task<StatsSeriesDto> SeriesAsync(StatsSeriesQuery query, CancellationToken ct);
}

/// <summary>UC-ADM-02, BR-ADM-14: thống kê cho Admin. Ngày tính theo giờ Việt Nam.</summary>
public sealed class StatsService(
    IAdminRepository admin,
    TimeProvider clock,
    IValidator<StatsQuery> validator,
    IValidator<StatsSeriesQuery> seriesValidator) : IStatsService
{
    public async Task<StatsOverviewDto> OverviewAsync(StatsQuery query, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(query, ct);
        var (from, to) = StatsRange.Resolve(query.From, query.To, VietnamTime.Today(clock));
        await validator.ValidateAndThrowAsync(new StatsQuery(from, to), ct);
        var (start, end) = (VietnamTime.StartOfDayUtc(from), VietnamTime.StartOfDayUtc(to.AddDays(1)));

        var (gross, refunded) = await admin.SumRevenueAsync(start, end, ct);
        var ai = await admin.CountAiOutcomesAsync(start, end, ct);
        var fallbacks = ai.Where(r => r.Key.StartsWith("fallback/", StringComparison.Ordinal))
            .Select(r => new CountDto(r.Key["fallback/".Length..], r.Count)).ToList();
        return new StatsOverviewDto(
            from, to,
            Map(await admin.CountNewUsersAsync(start, end, ct)),
            await admin.CountNewCouplesAsync(start, end, ct),
            await admin.CountNewPostsAsync(start, end, ct),
            Map(await admin.CountBookingsAsync(start, end, ct)),
            Map(await admin.CountReportsAsync(start, end, ct)),
            new RevenueDto(gross, refunded, gross - refunded),
            Map(await admin.CountActiveSubscriptionsAsync(clock.GetUtcNow().UtcDateTime, ct)),
            await admin.CountAiSuccessAsync(start, end, ct),
            ai.Where(r => r.Key == "success").Sum(r => r.Count),
            fallbacks.Sum(r => r.Count),
            fallbacks,
            ai.Where(r => r.Key == "failed").Sum(r => r.Count));
    }

    public async Task<StatsSeriesDto> SeriesAsync(StatsSeriesQuery query, CancellationToken ct)
    {
        await seriesValidator.ValidateAndThrowAsync(query, ct);
        var (from, to) = StatsRange.Resolve(query.From, query.To, VietnamTime.Today(clock));
        await seriesValidator.ValidateAndThrowAsync(query with { From = from, To = to }, ct);
        var rows = await admin.DailyAsync(
            StatsRange.Metrics[query.Metric!], VietnamTime.StartOfDayUtc(from), VietnamTime.StartOfDayUtc(to.AddDays(1)), ct);
        return new StatsSeriesDto(query.Metric!, from, to, StatsRange.Fill(from, to, rows));
    }

    private static IReadOnlyList<CountDto> Map(IReadOnlyList<CountRow> rows) => rows.Select(r => new CountDto(r.Key, r.Count)).ToList();
}
