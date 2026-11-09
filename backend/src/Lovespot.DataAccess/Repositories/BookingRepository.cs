using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Truy cập bookings. Trạng thái và mốc thời gian cần lọc do lớp Business truyền xuống.</summary>
public interface IBookingRepository
{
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
