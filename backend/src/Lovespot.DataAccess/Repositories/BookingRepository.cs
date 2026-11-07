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
}
