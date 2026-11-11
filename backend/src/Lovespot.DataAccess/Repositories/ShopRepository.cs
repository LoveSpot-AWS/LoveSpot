using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Một dòng trong hàng đợi duyệt Shop: Shop kèm địa điểm và tài khoản chủ quán.</summary>
public sealed record ShopWithDetails(Shop Shop, Place Place, User Owner);

/// <summary>Thông tin hiển thị một Shop: tên, ảnh đầu tiên của địa điểm, trạng thái Shop và tài khoản chủ quán.</summary>
public sealed record ShopCard(
    Guid ShopId, Guid OwnerUserId, ShopStatus Status, string BusinessName, string? ImageUrl, UserStatus OwnerStatus);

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
    /// <summary>Địa điểm đã có Shop (khác <paramref name="exceptShopId"/>) ở một trong các trạng thái <paramref name="holding"/>.</summary>
    Task<bool> IsPlaceTakenAsync(Guid placeId, Guid? exceptShopId, IReadOnlyCollection<ShopStatus> holding, CancellationToken ct);

    /// <summary>Shop có trạng thái cho trước của một địa điểm.</summary>
    Task<Shop?> GetByPlaceAsync(Guid placeId, ShopStatus status, CancellationToken ct);

    /// <summary>Shop theo trạng thái, cũ nhất trước, kèm địa điểm và chủ quán.</summary>
    Task<IReadOnlyList<ShopWithDetails>> ListAsync(ShopStatus status, int skip, int take, CancellationToken ct);

    /// <summary>Id Shop theo chủ quán (users.id), cho các chủ quán trong danh sách.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> GetIdsByOwnersAsync(IReadOnlyCollection<Guid> ownerUserIds, CancellationToken ct);

    /// <summary>Thẻ hiển thị của các Shop; ảnh là place_images có sort_order nhỏ nhất của địa điểm.</summary>
    Task<IReadOnlyDictionary<Guid, ShopCard>> GetCardsAsync(IReadOnlyCollection<Guid> shopIds, CancellationToken ct);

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

    public Task<bool> IsPlaceTakenAsync(
        Guid placeId, Guid? exceptShopId, IReadOnlyCollection<ShopStatus> holding, CancellationToken ct) =>
        db.Shops.AnyAsync(s => s.PlaceId == placeId && holding.Contains(s.Status) && s.Id != exceptShopId, ct);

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

    public async Task<IReadOnlyDictionary<Guid, Guid>> GetIdsByOwnersAsync(
        IReadOnlyCollection<Guid> ownerUserIds, CancellationToken ct) =>
        await db.Shops.AsNoTracking()
            .Where(s => ownerUserIds.Contains(s.OwnerUserId))
            .ToDictionaryAsync(s => s.OwnerUserId, s => s.Id, ct);

    public async Task<IReadOnlyDictionary<Guid, ShopCard>> GetCardsAsync(
        IReadOnlyCollection<Guid> shopIds, CancellationToken ct) =>
        await db.Shops.AsNoTracking()
            .Where(s => shopIds.Contains(s.Id))
            .Join(db.Users.IgnoreQueryFilters(), s => s.OwnerUserId, u => u.Id, (s, u) => new ShopCard(
                s.Id,
                s.OwnerUserId,
                s.Status,
                s.BusinessName,
                db.PlaceImages.Where(i => i.PlaceId == s.PlaceId).OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
                    .Select(i => i.Url).FirstOrDefault(),
                u.DeletedAt != null ? UserStatus.Deactivated : u.Status))
            .ToDictionaryAsync(c => c.ShopId, ct);

    public void Add(Shop shop) => db.Shops.Add(shop);
}
