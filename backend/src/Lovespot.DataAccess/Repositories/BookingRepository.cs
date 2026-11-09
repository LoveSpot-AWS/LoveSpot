using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Đơn kèm Shop, địa điểm của Shop và khách đặt.</summary>
public sealed record BookingDetails(Booking Booking, Shop Shop, Place Place, User Customer);

/// <summary>Truy cập bookings. Trạng thái và mốc thời gian cần lọc do lớp Business truyền xuống.</summary>
public interface IBookingRepository
{
    void Add(Booking booking);

    Task<Booking?> GetForUpdateAsync(Guid id, CancellationToken ct);

    Task<BookingDetails?> GetDetailsAsync(Guid id, CancellationToken ct);

    /// <summary>Đơn của khách, giờ hẹn mới nhất trước; lọc trạng thái nếu có.</summary>
    Task<IReadOnlyList<BookingDetails>> ListForCustomerAsync(
        Guid userId, BookingStatus? status, int skip, int take, CancellationToken ct);

    /// <summary>Đơn của một Shop, giờ hẹn sớm nhất trước; lọc trạng thái và khoảng giờ hẹn [from, to) nếu có.</summary>
    Task<IReadOnlyList<BookingDetails>> ListForShopAsync(
        Guid shopId, BookingStatus? status, DateTime? from, DateTime? to, int skip, int take, CancellationToken ct);

    /// <summary>Đơn của một khách tại một Shop, có trạng thái trong danh sách và giờ hẹn sau <paramref name="after"/>; có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Booking>> GetBetweenForUpdateAsync(
        Guid userId, Guid shopId, IReadOnlyCollection<BookingStatus> statuses, DateTime after, CancellationToken ct);

    /// <summary>Số lần Shop hủy đơn đã xác nhận (BR-BKG-16), cùng điều kiện với <see cref="BookingFlags.IsShopCancellation"/>.</summary>
    Task<int> CountShopCancellationsAsync(Guid shopId, CancellationToken ct);

    /// <summary>Đơn của một Shop có trạng thái trong danh sách và giờ hẹn sau <paramref name="after"/>; có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Booking>> GetByShopForUpdateAsync(
        Guid shopId, IReadOnlyCollection<BookingStatus> statuses, DateTime after, CancellationToken ct);

    /// <summary>Đơn có trạng thái cho trước và giờ hẹn trước <paramref name="before"/>, có theo dõi thay đổi (BR-BKG-09).</summary>
    Task<IReadOnlyList<Booking>> GetDueForUpdateAsync(BookingStatus status, DateTime before, int take, CancellationToken ct);

    /// <summary>Đơn do người dùng đặt, có trạng thái trong danh sách và giờ hẹn sau <paramref name="after"/>; có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Booking>> GetByUserForUpdateAsync(
        Guid userId, IReadOnlyCollection<BookingStatus> statuses, DateTime after, CancellationToken ct);

    /// <summary>Có đơn của khách ở Shop do người dùng này sở hữu, với trạng thái trong danh sách và giờ hẹn sau <paramref name="after"/>.</summary>
    Task<bool> AnyForShopOwnerAsync(
        Guid ownerUserId, IReadOnlyCollection<BookingStatus> statuses, DateTime after, CancellationToken ct);

    /// <summary>Đơn đặt chỗ (mọi trạng thái) gắn với các chặng plan, không theo dõi thay đổi (BR-BKG-10).</summary>
    Task<IReadOnlyList<Booking>> GetByPlanItemsAsync(IReadOnlyCollection<Guid> planItemIds, CancellationToken ct);

    /// <summary>Trong <paramref name="userIds"/>, những khách có đơn đặt chỗ (mọi trạng thái) với Shop.</summary>
    Task<HashSet<Guid>> GetCustomersWithBookingsAsync(Guid shopId, IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}

public sealed class BookingRepository(AppDbContext db) : IBookingRepository
{
    public void Add(Booking booking) => db.Bookings.Add(booking);

    public Task<Booking?> GetForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Bookings.FirstOrDefaultAsync(b => b.Id == id, ct);

    public Task<BookingDetails?> GetDetailsAsync(Guid id, CancellationToken ct) =>
        Details(db.Bookings.AsNoTracking().Where(b => b.Id == id)).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<BookingDetails>> ListForCustomerAsync(
        Guid userId, BookingStatus? status, int skip, int take, CancellationToken ct) =>
        await Details(db.Bookings.AsNoTracking()
                .Where(b => b.UserId == userId && (status == null || b.Status == status))
                .OrderByDescending(b => b.BookingTime).ThenBy(b => b.Id)
                .Skip(skip)
                .Take(take))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<BookingDetails>> ListForShopAsync(
        Guid shopId, BookingStatus? status, DateTime? from, DateTime? to, int skip, int take, CancellationToken ct) =>
        await Details(db.Bookings.AsNoTracking()
                .Where(b => b.ShopId == shopId && (status == null || b.Status == status))
                .Where(b => (from == null || b.BookingTime >= from) && (to == null || b.BookingTime < to))
                .OrderBy(b => b.BookingTime).ThenBy(b => b.Id)
                .Skip(skip)
                .Take(take))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Booking>> GetBetweenForUpdateAsync(
        Guid userId, Guid shopId, IReadOnlyCollection<BookingStatus> statuses, DateTime after, CancellationToken ct) =>
        await db.Bookings
            .Where(b => b.UserId == userId && b.ShopId == shopId && statuses.Contains(b.Status) && b.BookingTime > after)
            .ToListAsync(ct);

    public Task<int> CountShopCancellationsAsync(Guid shopId, CancellationToken ct) =>
        db.Bookings.Where(b => b.ShopId == shopId).CountAsync(BookingFlags.IsShopCancellation, ct);

    public async Task<IReadOnlyList<Booking>> GetByShopForUpdateAsync(
        Guid shopId, IReadOnlyCollection<BookingStatus> statuses, DateTime after, CancellationToken ct) =>
        await db.Bookings
            .Where(b => b.ShopId == shopId && statuses.Contains(b.Status) && b.BookingTime > after)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Booking>> GetDueForUpdateAsync(
        BookingStatus status, DateTime before, int take, CancellationToken ct) =>
        await db.Bookings
            .Where(b => b.Status == status && b.BookingTime < before)
            .OrderBy(b => b.BookingTime)
            .Take(take)
            .ToListAsync(ct);

    /// <summary>Tài khoản, địa điểm đã xóa mềm vẫn hiện (đơn cũ giữ làm bằng chứng, BR-BKG-12).</summary>
    private IQueryable<BookingDetails> Details(IQueryable<Booking> bookings) =>
        bookings
            .Join(db.Shops, b => b.ShopId, s => s.Id, (b, s) => new { b, s })
            .Join(db.Places.IgnoreQueryFilters(), x => x.s.PlaceId, p => p.Id, (x, p) => new { x.b, x.s, p })
            .Join(db.Users.IgnoreQueryFilters(), x => x.b.UserId, u => u.Id, (x, u) => new BookingDetails(x.b, x.s, x.p, u));

    public async Task<IReadOnlyList<Booking>> GetByUserForUpdateAsync(
        Guid userId, IReadOnlyCollection<BookingStatus> statuses, DateTime after, CancellationToken ct) =>
        await db.Bookings
            .Where(b => b.UserId == userId && statuses.Contains(b.Status) && b.BookingTime > after)
            .OrderBy(b => b.BookingTime)
            .ToListAsync(ct);

    public Task<bool> AnyForShopOwnerAsync(
        Guid ownerUserId, IReadOnlyCollection<BookingStatus> statuses, DateTime after, CancellationToken ct) =>
        db.Bookings
            .Where(b => statuses.Contains(b.Status) && b.BookingTime > after)
            .Join(db.Shops.Where(s => s.OwnerUserId == ownerUserId), b => b.ShopId, s => s.Id, (b, _) => b)
            .AnyAsync(ct);

    public async Task<IReadOnlyList<Booking>> GetByPlanItemsAsync(IReadOnlyCollection<Guid> planItemIds, CancellationToken ct) =>
        await db.Bookings.AsNoTracking()
            .Where(b => b.PlanItemId != null && planItemIds.Contains(b.PlanItemId.Value))
            .ToListAsync(ct);

    public async Task<HashSet<Guid>> GetCustomersWithBookingsAsync(
        Guid shopId, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        (await db.Bookings.AsNoTracking()
            .Where(b => b.ShopId == shopId && userIds.Contains(b.UserId))
            .Select(b => b.UserId)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();
}

/// <summary>Điều kiện gắn cờ trên đơn, dùng chung cho truy vấn và cho test.</summary>
public static class BookingFlags
{
    /// <summary>
    /// BR-BKG-16: Shop hủy một đơn đã xác nhận. Đơn bị hủy bởi hệ thống (tự đóng quá giờ BR-BKG-09, chặn nhau BR-MAT-29)
    /// không tính.
    /// </summary>
    public static readonly System.Linq.Expressions.Expression<Func<Booking, bool>> IsShopCancellation =
        b => b.Status == BookingStatus.Cancelled && b.CancelledBy == BookingCancelledBy.Shop && b.ConfirmedAt != null;
}
