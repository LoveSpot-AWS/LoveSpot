using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Một dòng trong hàng đợi duyệt Shop: Shop kèm địa điểm và tài khoản chủ quán.</summary>
public sealed record ShopWithDetails(Shop Shop, Place Place, User Owner);

/// <summary>Truy cập shops.</summary>
public interface IShopRepository
{
    Task<Shop?> GetByOwnerAsync(Guid ownerUserId, CancellationToken ct);

    Task<Shop?> GetByOwnerForUpdateAsync(Guid ownerUserId, CancellationToken ct);

    Task<Shop?> GetForUpdateAsync(Guid id, CancellationToken ct);

    Task<Shop?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Chủ sở hữu (users.id) của từng Shop trong danh sách.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> GetOwnerIdsAsync(IReadOnlyCollection<Guid> shopIds, CancellationToken ct);

    /// <summary>Địa điểm đã có Shop chưa bị từ chối (pending hoặc approved), không tính Shop <paramref name="exceptShopId"/>.</summary>
    Task<bool> IsPlaceTakenAsync(Guid placeId, Guid? exceptShopId, CancellationToken ct);

    /// <summary>Shop có trạng thái cho trước của một địa điểm.</summary>
    Task<Shop?> GetByPlaceAsync(Guid placeId, ShopStatus status, CancellationToken ct);

    /// <summary>Shop theo trạng thái, cũ nhất trước, kèm địa điểm và chủ quán.</summary>
    Task<IReadOnlyList<ShopWithDetails>> ListAsync(ShopStatus status, int skip, int take, CancellationToken ct);

    void Add(Shop shop);
}

public sealed class ShopRepository(AppDbContext db) : IShopRepository
{
    public Task<Shop?> GetByOwnerAsync(Guid ownerUserId, CancellationToken ct) =>
        db.Shops.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == ownerUserId, ct);

    public Task<Shop?> GetByOwnerForUpdateAsync(Guid ownerUserId, CancellationToken ct) =>
        db.Shops.FirstOrDefaultAsync(s => s.OwnerUserId == ownerUserId, ct);

    public Task<Shop?> GetForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Shops.FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<Shop?> GetAsync(Guid id, CancellationToken ct) =>
        db.Shops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyDictionary<Guid, Guid>> GetOwnerIdsAsync(IReadOnlyCollection<Guid> shopIds, CancellationToken ct) =>
        await db.Shops.AsNoTracking()
            .Where(s => shopIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.OwnerUserId, ct);

    public Task<bool> IsPlaceTakenAsync(Guid placeId, Guid? exceptShopId, CancellationToken ct) =>
        db.Shops.AnyAsync(s => s.PlaceId == placeId && s.Status != ShopStatus.Rejected && s.Id != exceptShopId, ct);

    public Task<Shop?> GetByPlaceAsync(Guid placeId, ShopStatus status, CancellationToken ct) =>
        db.Shops.AsNoTracking().FirstOrDefaultAsync(s => s.PlaceId == placeId && s.Status == status, ct);

    public async Task<IReadOnlyList<ShopWithDetails>> ListAsync(ShopStatus status, int skip, int take, CancellationToken ct) =>
        await db.Shops.AsNoTracking()
            .Where(s => s.Status == status)
            .Join(db.Places.IgnoreQueryFilters(), s => s.PlaceId, p => p.Id, (s, p) => new { s, p })
            .Join(db.Users.IgnoreQueryFilters(), x => x.s.OwnerUserId, u => u.Id, (x, u) => new { x.s, x.p, u })
            .OrderBy(x => x.s.UpdatedAt ?? x.s.CreatedAt)
            .ThenBy(x => x.s.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new ShopWithDetails(x.s, x.p, x.u))
            .ToListAsync(ct);

    public void Add(Shop shop) => db.Shops.Add(shop);
}
