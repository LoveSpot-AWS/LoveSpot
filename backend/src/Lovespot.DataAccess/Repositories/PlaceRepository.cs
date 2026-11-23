using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>
/// Điều kiện tìm địa điểm. Lớp Business quyết định giá trị (ví dụ chỉ địa điểm active cho Guest), repository chỉ lọc.
/// </summary>
/// <param name="TagIds">Địa điểm phải có tất cả các tag này.</param>
/// <param name="MinPrice">Giữ địa điểm có price_max ≥ giá trị này.</param>
/// <param name="MaxPrice">Giữ địa điểm có price_min ≤ giá trị này.</param>
public sealed record PlaceSearch(
    PlaceStatus Status,
    int? CategoryId = null,
    string? Keyword = null,
    IReadOnlyCollection<int>? TagIds = null,
    int? MinPrice = null,
    int? MaxPrice = null,
    decimal? MinLat = null,
    decimal? MaxLat = null,
    decimal? MinLng = null,
    decimal? MaxLng = null);

/// <summary>
/// Truy cập places, categories, tags loại place, place_tags, place_images, saved_places.
/// Repository chỉ đọc ghi dữ liệu, không chứa quy tắc nghiệp vụ.
/// </summary>
public interface IPlaceRepository
{
    /// <summary>Trả về tối đa <paramref name="take"/> dòng, kèm Category, sắp theo tên.</summary>
    Task<IReadOnlyList<Place>> SearchAsync(PlaceSearch search, int skip, int take, CancellationToken ct);

    /// <summary>Kèm Category, không theo dõi thay đổi.</summary>
    Task<Place?> GetByIdAsync(Guid id, CancellationToken ct);

    Task<Place?> GetForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Địa điểm theo danh sách id, kể cả đã xóa mềm (để bài cũ vẫn hiện tên địa điểm).</summary>
    Task<IReadOnlyList<Place>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    Task<IReadOnlyList<PlaceImage>> GetImagesAsync(Guid placeId, CancellationToken ct);

    /// <summary>Ảnh của địa điểm (có theo dõi thay đổi, để đổi thứ tự hoặc xóa), theo sort_order.</summary>
    Task<List<PlaceImage>> GetImagesForUpdateAsync(Guid placeId, CancellationToken ct);

    /// <summary>Đã có dòng place_images với url này (key ảnh đã xác nhận rồi).</summary>
    Task<bool> ImageUrlExistsAsync(string url, CancellationToken ct);

    void RemoveImage(PlaceImage image);

    Task<IReadOnlyList<Tag>> GetTagsAsync(Guid placeId, CancellationToken ct);

    /// <summary>Địa điểm do người dùng này đề xuất (không tính địa điểm nạp từ bộ dữ liệu), mới nhất trước.</summary>
    Task<IReadOnlyList<Place>> GetProposedByAsync(Guid userId, int skip, int take, CancellationToken ct);

    /// <summary>Địa điểm đề xuất (không tính địa điểm nạp từ bộ dữ liệu) theo trạng thái, cũ nhất trước.</summary>
    Task<IReadOnlyList<Place>> GetProposalsAsync(PlaceStatus status, int skip, int take, CancellationToken ct);

    void Add(Place place);

    void AddImages(IEnumerable<PlaceImage> images);

    void AddTags(IEnumerable<PlaceTag> tags);

    /// <summary>external_id đã có trong bảng places (kể cả địa điểm đã xóa mềm), trong danh sách cho trước.</summary>
    Task<HashSet<string>> GetExistingExternalIdsAsync(IReadOnlyCollection<string> externalIds, CancellationToken ct);

    void AddCategory(Category category);

    /// <summary>Thêm tag vào danh mục tags (không gắn vào địa điểm).</summary>
    void AddTagToCatalog(Tag tag);

    /// <summary>Thay toàn bộ ảnh của địa điểm theo thứ tự cho trước (xóa dòng cũ, thêm dòng mới).</summary>
    Task ReplaceImagesAsync(Guid placeId, IReadOnlyList<string> urls, CancellationToken ct);

    /// <summary>Thay toàn bộ tag: thêm tag mới, bỏ tag không còn chọn.</summary>
    Task ReplaceTagsAsync(Guid placeId, IReadOnlyCollection<int> tagIds, CancellationToken ct);

    Task<IReadOnlyList<Category>> GetCategoriesAsync(CancellationToken ct);

    Task<bool> CategoryExistsAsync(int id, CancellationToken ct);

    Task<IReadOnlyList<Tag>> GetPlaceTagCatalogAsync(CancellationToken ct);

    /// <summary>Số id trong danh sách là tag loại place.</summary>
    Task<int> CountPlaceTagsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    Task<bool> IsSavedAsync(Guid userId, Guid placeId, CancellationToken ct);

    void AddSaved(SavedPlace saved);

    Task RemoveSavedAsync(Guid userId, Guid placeId, CancellationToken ct);

    /// <summary>Địa điểm đã lưu có trạng thái cho trước, mới lưu nhất trước, kèm Category.</summary>
    Task<IReadOnlyList<Place>> GetSavedAsync(Guid userId, PlaceStatus status, int skip, int take, CancellationToken ct);

    /// <summary>
    /// Số sao trung bình và số bài review đang hiển thị của từng địa điểm: bài loại review có rating, trạng thái visible, chưa xóa,
    /// tác giả có trạng thái trong <paramref name="authorStatuses"/>. Địa điểm chưa có review thì không có trong kết quả.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, (decimal Average, int Count)>> GetReviewStatsAsync(
        IReadOnlyCollection<Guid> placeIds, IReadOnlyCollection<UserStatus> authorStatuses, CancellationToken ct);

    /// <summary>
    /// Địa điểm active có hoạt động từ <paramref name="since"/>: điểm = số lượt lưu + số review tốt (rating ≥ <paramref name="goodRating"/>,
    /// đang hiển thị, tác giả hợp lệ). Chỉ địa điểm có điểm > 0; địa điểm có ảnh thật trước (BR-PLC-20, BR-PLC-24), rồi điểm cao
    /// trước, kèm Category.
    /// </summary>
    Task<IReadOnlyList<(Place Place, int Score)>> GetMostActiveAsync(
        DateTime since, int goodRating, IReadOnlyCollection<UserStatus> authorStatuses, int take, CancellationToken ct);

    /// <summary>
    /// Địa điểm active, trừ các id cho trước, kèm Category: có ảnh thật trước (BR-PLC-20, BR-PLC-24), rồi mới cập nhật nhất
    /// (updated_at, không có thì created_at).
    /// </summary>
    Task<IReadOnlyList<Place>> GetRecentlyUpdatedAsync(IReadOnlyCollection<Guid> excludeIds, int take, CancellationToken ct);

    /// <summary>Ảnh đầu tiên (sort_order nhỏ nhất) của từng địa điểm có ảnh.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetFirstImagesAsync(IReadOnlyCollection<Guid> placeIds, CancellationToken ct);
}

public sealed class PlaceRepository(AppDbContext db) : IPlaceRepository
{
    public async Task<IReadOnlyList<Place>> SearchAsync(PlaceSearch search, int skip, int take, CancellationToken ct)
    {
        var query = db.Places.AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.Status == search.Status);

        if (search.CategoryId is { } categoryId)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        if (!string.IsNullOrWhiteSpace(search.Keyword))
        {
            var q = search.Keyword.Trim().ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(q) || p.Address.ToLower().Contains(q));
        }

        if (search.TagIds is { Count: > 0 } tagIds)
        {
            var count = tagIds.Count;
            query = query.Where(p => db.PlaceTags.Count(pt => pt.PlaceId == p.Id && tagIds.Contains(pt.TagId)) == count);
        }

        if (search.MinPrice is { } minPrice)
        {
            query = query.Where(p => p.PriceMax >= minPrice);
        }

        if (search.MaxPrice is { } maxPrice)
        {
            query = query.Where(p => p.PriceMin <= maxPrice);
        }

        if (search.MinLat is { } minLat) query = query.Where(p => p.Lat >= minLat);
        if (search.MaxLat is { } maxLat) query = query.Where(p => p.Lat <= maxLat);
        if (search.MinLng is { } minLng) query = query.Where(p => p.Lng >= minLng);
        if (search.MaxLng is { } maxLng) query = query.Where(p => p.Lng <= maxLng);

        return await query
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);
    }

    public Task<Place?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Places.AsNoTracking()
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Place?> GetForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Places.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Place>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await db.Places.IgnoreQueryFilters().AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<PlaceImage>> GetImagesAsync(Guid placeId, CancellationToken ct) =>
        await db.PlaceImages.AsNoTracking()
            .Where(i => i.PlaceId == placeId)
            .OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
            .ToListAsync(ct);

    public Task<List<PlaceImage>> GetImagesForUpdateAsync(Guid placeId, CancellationToken ct) =>
        db.PlaceImages.Where(i => i.PlaceId == placeId).OrderBy(i => i.SortOrder).ThenBy(i => i.Id).ToListAsync(ct);

    public Task<bool> ImageUrlExistsAsync(string url, CancellationToken ct) => db.PlaceImages.AnyAsync(i => i.Url == url, ct);

    public void RemoveImage(PlaceImage image) => db.PlaceImages.Remove(image);

    public async Task<IReadOnlyList<Tag>> GetTagsAsync(Guid placeId, CancellationToken ct) =>
        await db.PlaceTags.AsNoTracking()
            .Where(pt => pt.PlaceId == placeId)
            .Join(db.Tags, pt => pt.TagId, t => t.Id, (_, t) => t)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Place>> GetProposedByAsync(Guid userId, int skip, int take, CancellationToken ct) =>
        await db.Places.AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.CreatedBy == userId && p.Source != PlaceSource.Imported)
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Place>> GetProposalsAsync(PlaceStatus status, int skip, int take, CancellationToken ct) =>
        await db.Places.AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.Status == status && p.Source != PlaceSource.Imported)
            .OrderBy(p => p.CreatedAt)
            .ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public void Add(Place place) => db.Places.Add(place);

    public void AddImages(IEnumerable<PlaceImage> images) => db.PlaceImages.AddRange(images);

    public void AddTags(IEnumerable<PlaceTag> tags) => db.PlaceTags.AddRange(tags);

    public async Task<HashSet<string>> GetExistingExternalIdsAsync(IReadOnlyCollection<string> externalIds, CancellationToken ct)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chunk in externalIds.Chunk(1000))
        {
            found.UnionWith(await db.Places.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.ExternalId != null && chunk.Contains(p.ExternalId))
                .Select(p => p.ExternalId!).ToListAsync(ct));
        }

        return found;
    }

    public void AddCategory(Category category) => db.Categories.Add(category);

    public void AddTagToCatalog(Tag tag) => db.Tags.Add(tag);

    public async Task ReplaceImagesAsync(Guid placeId, IReadOnlyList<string> urls, CancellationToken ct)
    {
        db.PlaceImages.RemoveRange(await db.PlaceImages.Where(i => i.PlaceId == placeId).ToListAsync(ct));
        db.PlaceImages.AddRange(urls.Select((url, i) => new PlaceImage { PlaceId = placeId, Url = url, SortOrder = i }));
    }

    public async Task ReplaceTagsAsync(Guid placeId, IReadOnlyCollection<int> tagIds, CancellationToken ct)
    {
        var current = await db.PlaceTags.Where(t => t.PlaceId == placeId).ToListAsync(ct);
        db.PlaceTags.RemoveRange(current.Where(t => !tagIds.Contains(t.TagId)));
        db.PlaceTags.AddRange(tagIds.Where(id => current.All(t => t.TagId != id))
            .Select(id => new PlaceTag { PlaceId = placeId, TagId = id }));
    }

    public async Task<IReadOnlyList<Category>> GetCategoriesAsync(CancellationToken ct) =>
        await db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct);

    public Task<bool> CategoryExistsAsync(int id, CancellationToken ct) =>
        db.Categories.AnyAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<Tag>> GetPlaceTagCatalogAsync(CancellationToken ct) =>
        await db.Tags.AsNoTracking().Where(t => t.Type == TagType.Place).OrderBy(t => t.Name).ToListAsync(ct);

    public Task<int> CountPlaceTagsAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        db.Tags.CountAsync(t => t.Type == TagType.Place && ids.Contains(t.Id), ct);

    public Task<bool> IsSavedAsync(Guid userId, Guid placeId, CancellationToken ct) =>
        db.SavedPlaces.AnyAsync(s => s.UserId == userId && s.PlaceId == placeId, ct);

    public void AddSaved(SavedPlace saved) => db.SavedPlaces.Add(saved);

    public async Task RemoveSavedAsync(Guid userId, Guid placeId, CancellationToken ct)
    {
        var saved = await db.SavedPlaces.FirstOrDefaultAsync(s => s.UserId == userId && s.PlaceId == placeId, ct);
        if (saved is not null)
        {
            db.SavedPlaces.Remove(saved);
        }
    }

    public async Task<IReadOnlyList<Place>> GetSavedAsync(
        Guid userId, PlaceStatus status, int skip, int take, CancellationToken ct) =>
        await db.SavedPlaces.AsNoTracking()
            .Where(s => s.UserId == userId)
            .Join(db.Places.Include(p => p.Category), s => s.PlaceId, p => p.Id, (s, p) => new { s.CreatedAt, Place = p })
            .Where(x => x.Place.Status == status)
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Place.Id)
            .Select(x => x.Place)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, (decimal Average, int Count)>> GetReviewStatsAsync(
        IReadOnlyCollection<Guid> placeIds, IReadOnlyCollection<UserStatus> authorStatuses, CancellationToken ct)
    {
        if (placeIds.Count == 0)
        {
            return new Dictionary<Guid, (decimal, int)>();
        }

        var rows = await VisibleReviews(authorStatuses)
            .Where(p => placeIds.Contains(p.PlaceId!.Value))
            .GroupBy(p => p.PlaceId!.Value)
            .Select(g => new { g.Key, Average = g.Average(p => (decimal)p.Rating!.Value), Count = g.Count() })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Key, r => (decimal.Round(r.Average, 1), r.Count));
    }

    public async Task<IReadOnlyList<(Place Place, int Score)>> GetMostActiveAsync(
        DateTime since, int goodRating, IReadOnlyCollection<UserStatus> authorStatuses, int take, CancellationToken ct)
    {
        var saves = db.SavedPlaces.Where(s => s.CreatedAt >= since).Select(s => s.PlaceId);
        var goodReviews = VisibleReviews(authorStatuses)
            .Where(p => p.CreatedAt >= since && p.Rating >= goodRating).Select(p => p.PlaceId!.Value);
        var scored = await saves.Concat(goodReviews)
            .GroupBy(id => id)
            .Select(g => new { PlaceId = g.Key, Score = g.Count() })
            .Join(db.Places.AsNoTracking().Include(p => p.Category).Where(p => p.Status == PlaceStatus.Active),
                s => s.PlaceId, p => p.Id, (s, p) => new { Place = p, s.Score })
            .OrderByDescending(x => db.PlaceImages.Any(i => i.PlaceId == x.Place.Id))
            .ThenByDescending(x => x.Score).ThenBy(x => x.Place.Name)
            .Take(take)
            .ToListAsync(ct);
        return scored.Select(x => (x.Place, x.Score)).ToList();
    }

    public async Task<IReadOnlyList<Place>> GetRecentlyUpdatedAsync(IReadOnlyCollection<Guid> excludeIds, int take, CancellationToken ct) =>
        await db.Places.AsNoTracking().Include(p => p.Category)
            .Where(p => p.Status == PlaceStatus.Active && !excludeIds.Contains(p.Id))
            .OrderByDescending(p => db.PlaceImages.Any(i => i.PlaceId == p.Id))
            .ThenByDescending(p => p.UpdatedAt ?? p.CreatedAt).ThenBy(p => p.Id)
            .Take(take)
            .ToListAsync(ct);

    /// <summary>Bài review đang hiển thị: loại review, có rating và địa điểm, visible, chưa xóa, tác giả có trạng thái cho trước.</summary>
    private IQueryable<Post> VisibleReviews(IReadOnlyCollection<UserStatus> authorStatuses) =>
        db.Posts.AsNoTracking()
            .Where(p => p.PostType == PostType.Review && p.Rating != null && p.PlaceId != null && p.Status == PostStatus.Visible
                && db.Users.Any(u => u.Id == p.UserId && authorStatuses.Contains(u.Status)));

    public async Task<IReadOnlyDictionary<Guid, string>> GetFirstImagesAsync(IReadOnlyCollection<Guid> placeIds, CancellationToken ct) =>
        placeIds.Count == 0 ? new Dictionary<Guid, string>()
        : (await db.PlaceImages.AsNoTracking().Where(i => placeIds.Contains(i.PlaceId))
            .GroupBy(i => i.PlaceId)
            .Select(g => g.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).First())
            .ToListAsync(ct)).ToDictionary(i => i.PlaceId, i => i.Url);
}
