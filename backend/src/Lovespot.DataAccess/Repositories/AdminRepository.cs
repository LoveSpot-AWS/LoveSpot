using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Một nhóm đếm: khóa nhóm (ví dụ "member/active") và số lượng.</summary>
public sealed record CountRow(string Key, long Count);

/// <summary>Số liệu một ngày (giờ Việt Nam).</summary>
public sealed record DailyRow(DateOnly Day, long Value);

/// <summary>Số liệu cho thống kê (BR-ADM-14)</summary>
public enum StatMetric
{
    NewUsers,
    NewCouples,
    NewPosts,
    Bookings,
    Reports,
    Revenue,
    AiRequests,
}

/// <summary>
/// Đọc cho web quản trị: tìm tài khoản, tìm địa điểm mọi trạng thái, thống kê (BR-ADM-14).
/// Khoảng thời gian [from, to) tính bằng UTC; lớp Business đổi từ ngày giờ Việt Nam.
/// </summary>
public interface IAdminRepository
{
    /// <summary>Tìm theo email, họ tên (chứa, không phân biệt hoa thường), hoặc đúng id, số điện thoại. Mới nhất trước.</summary>
    Task<IReadOnlyList<User>> SearchUsersAsync(
        string? q, UserRole? role, UserStatus? status, int skip, int take, CancellationToken ct);

    /// <summary>Địa điểm chưa xóa, mọi trạng thái (hoặc một trạng thái), tìm theo tên, địa chỉ; sắp theo tên.</summary>
    Task<IReadOnlyList<Place>> SearchPlacesAsync(PlaceStatus? status, string? q, int skip, int take, CancellationToken ct);

    Task<Couple?> GetActiveCoupleOfAsync(Guid userId, CancellationToken ct);

    /// <summary>Gói đang hiệu lực mới nhất của người dùng, kèm tên gói.</summary>
    Task<(Subscription Subscription, string PackageName)?> GetCurrentSubscriptionAsync(Guid userId, DateTime now, CancellationToken ct);

    Task<IReadOnlyList<CountRow>> CountNewUsersAsync(DateTime from, DateTime to, CancellationToken ct);

    Task<long> CountNewCouplesAsync(DateTime from, DateTime to, CancellationToken ct);

    Task<long> CountNewPostsAsync(DateTime from, DateTime to, CancellationToken ct);

    Task<IReadOnlyList<CountRow>> CountBookingsAsync(DateTime from, DateTime to, CancellationToken ct);

    Task<IReadOnlyList<CountRow>> CountReportsAsync(DateTime from, DateTime to, CancellationToken ct);

    /// <summary>Tổng tiền thanh toán thành công (kể cả sau đó bị hoàn) theo paid_at, và tổng tiền hoàn theo refunded_at.</summary>
    Task<(long Gross, long Refunded)> SumRevenueAsync(DateTime from, DateTime to, CancellationToken ct);

    /// <summary>Gói đang hiệu lực tại thời điểm <paramref name="now"/>, theo tên gói.</summary>
    Task<IReadOnlyList<CountRow>> CountActiveSubscriptionsAsync(DateTime now, CancellationToken ct);

    /// <summary>Lượt AI thành công (có kết quả), giống cách tính hạn mức (BR-AI-05).</summary>
    Task<long> CountAiSuccessAsync(DateTime from, DateTime to, CancellationToken ct);

    /// <summary>Số liệu theo ngày giờ Việt Nam (UTC+7). Doanh thu theo ngày là tiền thu trừ tiền hoàn của ngày đó.</summary>
    Task<IReadOnlyList<DailyRow>> DailyAsync(StatMetric metric, DateTime from, DateTime to, CancellationToken ct);
}

public sealed class AdminRepository(AppDbContext db) : IAdminRepository
{
    public async Task<IReadOnlyList<User>> SearchUsersAsync(
        string? q, UserRole? role, UserStatus? status, int skip, int take, CancellationToken ct)
    {
        var query = db.Users.AsNoTracking();
        if (role is { } r)
        {
            query = query.Where(u => u.Role == r);
        }

        if (status is { } s)
        {
            query = query.Where(u => u.Status == s);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            if (Guid.TryParse(term, out var id))
            {
                query = query.Where(u => u.Id == id);
            }
            else
            {
                query = query.Where(u => EF.Functions.ILike(u.Email, pattern)
                    || EF.Functions.ILike(u.FullName, pattern)
                    || u.Phone == term);
            }
        }

        return await query.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id)
            .Skip(skip).Take(take).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Place>> SearchPlacesAsync(
        PlaceStatus? status, string? q, int skip, int take, CancellationToken ct)
    {
        var query = db.Places.AsNoTracking().Include(p => p.Category).AsQueryable();
        if (status is { } s)
        {
            query = query.Where(p => p.Status == s);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = "%" + q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern) || EF.Functions.ILike(p.Address, pattern));
        }

        return await query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(skip).Take(take).ToListAsync(ct);
    }

    public Task<Couple?> GetActiveCoupleOfAsync(Guid userId, CancellationToken ct) =>
        db.Couples.AsNoTracking().FirstOrDefaultAsync(
            c => c.Status == CoupleStatus.Active && (c.User1Id == userId || c.User2Id == userId), ct);

    public async Task<(Subscription Subscription, string PackageName)?> GetCurrentSubscriptionAsync(
        Guid userId, DateTime now, CancellationToken ct)
    {
        var row = await db.Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId && s.Status == SubscriptionStatus.Active && s.StartAt <= now
                && (s.EndAt == null || s.EndAt > now))
            .Join(db.Packages, s => s.PackageId, p => p.Id, (s, p) => new { s, p.Name })
            .OrderByDescending(x => x.s.StartAt)
            .FirstOrDefaultAsync(ct);
        return row is null ? null : (row.s, row.Name);
    }

    public async Task<IReadOnlyList<CountRow>> CountNewUsersAsync(DateTime from, DateTime to, CancellationToken ct) =>
        (await db.Users.AsNoTracking()
            .Where(u => u.CreatedAt >= from && u.CreatedAt < to)
            .GroupBy(u => new { u.Role, u.Status })
            .Select(g => new { g.Key.Role, g.Key.Status, Count = g.LongCount() })
            .ToListAsync(ct))
        .Select(x => new CountRow($"{Naming.ToSnakeCase(x.Role.ToString())}/{Naming.ToSnakeCase(x.Status.ToString())}", x.Count))
        .OrderBy(x => x.Key).ToList();

    public Task<long> CountNewCouplesAsync(DateTime from, DateTime to, CancellationToken ct) =>
        db.Couples.LongCountAsync(c => c.StartedAt >= from && c.StartedAt < to, ct);

    public Task<long> CountNewPostsAsync(DateTime from, DateTime to, CancellationToken ct) =>
        db.Posts.IgnoreQueryFilters().LongCountAsync(p => p.CreatedAt >= from && p.CreatedAt < to, ct);

    public async Task<IReadOnlyList<CountRow>> CountBookingsAsync(DateTime from, DateTime to, CancellationToken ct) =>
        (await db.Bookings.AsNoTracking()
            .Where(b => b.CreatedAt >= from && b.CreatedAt < to)
            .GroupBy(b => b.Status)
            .Select(g => new { g.Key, Count = g.LongCount() })
            .ToListAsync(ct))
        .Select(x => new CountRow(Naming.ToSnakeCase(x.Key.ToString()), x.Count)).OrderBy(x => x.Key).ToList();

    public async Task<IReadOnlyList<CountRow>> CountReportsAsync(DateTime from, DateTime to, CancellationToken ct) =>
        (await db.Reports.AsNoTracking()
            .Where(r => r.CreatedAt >= from && r.CreatedAt < to)
            .GroupBy(r => new { r.Source, r.Status })
            .Select(g => new { g.Key.Source, g.Key.Status, Count = g.LongCount() })
            .ToListAsync(ct))
        .Select(x => new CountRow($"{Naming.ToSnakeCase(x.Source.ToString())}/{Naming.ToSnakeCase(x.Status.ToString())}", x.Count))
        .OrderBy(x => x.Key).ToList();

    public async Task<(long Gross, long Refunded)> SumRevenueAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        var gross = await db.Payments
            .Where(p => (p.Status == PaymentStatus.Success || p.Status == PaymentStatus.Refunded)
                && p.PaidAt >= from && p.PaidAt < to)
            .SumAsync(p => (long)p.Amount, ct);
        var refunded = await db.Payments
            .Where(p => p.Status == PaymentStatus.Refunded && p.RefundedAt >= from && p.RefundedAt < to)
            .SumAsync(p => (long)p.Amount, ct);
        return (gross, refunded);
    }

    public async Task<IReadOnlyList<CountRow>> CountActiveSubscriptionsAsync(DateTime now, CancellationToken ct) =>
        (await db.Subscriptions.AsNoTracking()
            .Where(s => s.Status == SubscriptionStatus.Active && s.StartAt <= now && (s.EndAt == null || s.EndAt > now))
            .Join(db.Packages, s => s.PackageId, p => p.Id, (s, p) => p.Name)
            .GroupBy(name => name)
            .Select(g => new { g.Key, Count = g.LongCount() })
            .ToListAsync(ct))
        .Select(x => new CountRow(x.Key, x.Count)).OrderBy(x => x.Key).ToList();

    public Task<long> CountAiSuccessAsync(DateTime from, DateTime to, CancellationToken ct) =>
        db.AiRequests.LongCountAsync(r => r.CreatedAt >= from && r.CreatedAt < to && r.Response != null, ct);

    public async Task<IReadOnlyList<DailyRow>> DailyAsync(StatMetric metric, DateTime from, DateTime to, CancellationToken ct)
    {
        // Ngày theo giờ Việt Nam: cộng 7 giờ rồi lấy phần ngày.
        IQueryable<DateTime> times = metric switch
        {
            StatMetric.NewUsers => db.Users.Where(u => u.CreatedAt >= from && u.CreatedAt < to).Select(u => u.CreatedAt),
            StatMetric.NewCouples => db.Couples.Where(c => c.StartedAt >= from && c.StartedAt < to).Select(c => c.StartedAt!.Value),
            StatMetric.NewPosts => db.Posts.IgnoreQueryFilters().Where(p => p.CreatedAt >= from && p.CreatedAt < to)
                .Select(p => p.CreatedAt),
            StatMetric.Bookings => db.Bookings.Where(b => b.CreatedAt >= from && b.CreatedAt < to).Select(b => b.CreatedAt),
            StatMetric.Reports => db.Reports.Where(r => r.CreatedAt >= from && r.CreatedAt < to).Select(r => r.CreatedAt),
            StatMetric.AiRequests => db.AiRequests.Where(r => r.CreatedAt >= from && r.CreatedAt < to && r.Response != null)
                .Select(r => r.CreatedAt),
            _ => null!,
        };

        if (metric != StatMetric.Revenue)
        {
            var counts = await times.GroupBy(t => t.AddHours(7).Date)
                .Select(g => new { g.Key, Count = g.LongCount() }).ToListAsync(ct);
            return counts.Select(x => new DailyRow(DateOnly.FromDateTime(x.Key), x.Count)).OrderBy(x => x.Day).ToList();
        }

        var paid = await db.Payments
            .Where(p => (p.Status == PaymentStatus.Success || p.Status == PaymentStatus.Refunded) && p.PaidAt >= from && p.PaidAt < to)
            .GroupBy(p => p.PaidAt!.Value.AddHours(7).Date)
            .Select(g => new { g.Key, Sum = g.Sum(p => (long)p.Amount) }).ToListAsync(ct);
        var refunds = await db.Payments
            .Where(p => p.Status == PaymentStatus.Refunded && p.RefundedAt >= from && p.RefundedAt < to)
            .GroupBy(p => p.RefundedAt!.Value.AddHours(7).Date)
            .Select(g => new { g.Key, Sum = g.Sum(p => (long)p.Amount) }).ToListAsync(ct);
        return paid.Select(x => (x.Key, x.Sum)).Concat(refunds.Select(x => (x.Key, -x.Sum)))
            .GroupBy(x => x.Key)
            .Select(g => new DailyRow(DateOnly.FromDateTime(g.Key), g.Sum(x => x.Item2)))
            .OrderBy(x => x.Day).ToList();
    }
}
