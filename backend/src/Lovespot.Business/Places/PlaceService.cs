using System.Text.Json;
using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Social;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Places;

// DTO là thứ duy nhất lớp Business trả lên lớp API; entity của Data Access không đi ra ngoài lớp này.

/// <param name="AverageRating">Số sao trung bình (1 chữ số thập phân) từ review đang hiển thị (BR-PLC-19); null khi chưa có review.</param>
/// <param name="ReviewCount">Số review đang hiển thị (BR-PLC-19).</param>
/// <param name="ImageUrl">Ảnh đầu tiên của địa điểm, nếu có.</param>
public sealed record PlaceSummaryDto(
    Guid Id,
    string Name,
    string Address,
    decimal Lat,
    decimal Lng,
    string? CategoryName,
    int? PriceMin,
    int? PriceMax,
    decimal? AverageRating = null,
    int ReviewCount = 0,
    string? ImageUrl = null);

public sealed record TagDto(int Id, string Name);

public sealed record CategoryDto(int Id, string Name);

/// <summary>Shop đã được duyệt của địa điểm; có Shop đã duyệt thì quán nhận đặt chỗ (BR-PLC-05).</summary>
public sealed record PlaceShopDto(Guid Id, string BusinessName);

/// <param name="DataProvider">Nhà cung cấp dữ liệu của quán nhập vào (osm, prod_r, pilot_p…); null với quán người dùng, Shop tạo.
/// "osm" thì web ghi "© OpenStreetMap contributors" (BR-PLC-22).</param>
public sealed record PlaceDetailDto(
    Guid Id,
    string Name,
    string Address,
    decimal Lat,
    decimal Lng,
    int CategoryId,
    string? CategoryName,
    int? PriceMin,
    int? PriceMax,
    string? Phone,
    JsonElement? OpenHours,
    IReadOnlyList<string> Images,
    IReadOnlyList<TagDto> Tags,
    PlaceShopDto? Shop,
    bool Bookable,
    decimal? AverageRating = null,
    int ReviewCount = 0,
    string? DataProvider = null);

/// <param name="TagIds">Quán phải có tất cả các tag đã chọn (BR-PLC-13).</param>
/// <param name="MinPrice">Quán có giá cao nhất từ mức này trở lên.</param>
/// <param name="MaxPrice">Quán có giá thấp nhất từ mức này trở xuống.</param>
/// <param name="MinLat">Khung bản đồ: bốn giá trị MinLat, MaxLat, MinLng, MaxLng.</param>
public sealed record ListPlacesQuery(
    int? CategoryId,
    string? Q,
    int[]? TagIds = null,
    int? MinPrice = null,
    int? MaxPrice = null,
    decimal? MinLat = null,
    decimal? MaxLat = null,
    decimal? MinLng = null,
    decimal? MaxLng = null,
    int Page = 1,
    int PageSize = 20);

public sealed class ListPlacesQueryValidator : AbstractValidator<ListPlacesQuery>
{
    public ListPlacesQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
        RuleFor(x => x.Q).MaximumLength(100);
        RuleFor(x => x.TagIds!.Length).LessThanOrEqualTo(20).When(x => x.TagIds is not null);
        RuleFor(x => x.MinPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.MaxPrice).GreaterThanOrEqualTo(x => x.MinPrice ?? 0);
        RuleFor(x => x.MinLat).InclusiveBetween(-90, 90);
        RuleFor(x => x.MaxLat).InclusiveBetween(-90, 90).GreaterThanOrEqualTo(x => x.MinLat ?? -90);
        RuleFor(x => x.MinLng).InclusiveBetween(-180, 180);
        RuleFor(x => x.MaxLng).InclusiveBetween(-180, 180).GreaterThanOrEqualTo(x => x.MinLng ?? -180);
    }
}

public interface IPlaceService
{
    Task<PageResult<PlaceSummaryDto>> ListAsync(ListPlacesQuery query, CancellationToken ct);
    Task<PlaceDetailDto> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct);
    Task<IReadOnlyList<TagDto>> GetPlaceTagsAsync(CancellationToken ct);
    Task<PageResult<PlaceSummaryDto>> ListSavedAsync(PageQuery page, CancellationToken ct);
    Task SaveAsync(Guid placeId, CancellationToken ct);
    Task UnsaveAsync(Guid placeId, CancellationToken ct);
    Task<IReadOnlyList<PlaceSummaryDto>> FeaturedAsync(int limit, CancellationToken ct);
}

/// <summary>
/// UC-PLC-01 Xem bản đồ và địa điểm: Guest xem được (BR-ACC-01); chỉ hiện địa điểm active (BR-PLC-02),
/// địa điểm pending và rejected chỉ người đề xuất thấy qua đề xuất của mình.
/// UC-PLC-03 Lưu địa điểm: dành cho Member.
/// </summary>
public sealed class PlaceService(
    IPlaceRepository places,
    IShopRepository shops,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IValidator<ListPlacesQuery> validator,
    IValidator<PageQuery> pageValidator,
    TimeProvider clock,
    MediaUrls urls) : IPlaceService
{
    public async Task<PageResult<PlaceSummaryDto>> ListAsync(ListPlacesQuery query, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(query, ct);

        var search = new PlaceSearch(
            PlaceStatus.Active, query.CategoryId, query.Q, query.TagIds?.Distinct().ToList(),
            query.MinPrice, query.MaxPrice, query.MinLat, query.MaxLat, query.MinLng, query.MaxLng);
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await places.SearchAsync(search, page.Skip, page.Take, ct);
        return new PageResult<PlaceSummaryDto>(
            await SummariesAsync(rows.Take(page.PageSize).ToList(), ct), page.Page, page.PageSize, rows.Count > page.PageSize);
    }

    public async Task<PlaceDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var place = await places.GetByIdAsync(id, ct);

        // Địa điểm chưa duyệt, bị từ chối hoặc đã ẩn coi như không tồn tại với người xem (BR-PLC-02).
        if (place is null || place.Status != PlaceStatus.Active)
        {
            throw NotFound();
        }

        var images = await places.GetImagesAsync(id, ct);
        var tags = await places.GetTagsAsync(id, ct);
        var shop = await shops.GetByPlaceAsync(id, ShopStatus.Approved, ct);
        var stats = await places.GetReviewStatsAsync([id], SocialAccess.VisibleAuthorStatuses, ct);
        var (average, count) = stats.TryGetValue(id, out var s) ? s : (default(decimal?), 0);

        return new PlaceDetailDto(
            place.Id, place.Name, place.Address, place.Lat, place.Lng, place.CategoryId,
            place.Category?.Name, place.PriceMin, place.PriceMax, place.Phone, Json.Parse(place.OpenHours),
            images.Select(i => urls.Resolve(i.Url)).ToList(),
            tags.Select(t => new TagDto(t.Id, t.Name)).ToList(),
            shop is null ? null : new PlaceShopDto(shop.Id, shop.BusinessName),
            Bookable: shop is not null,
            AverageRating: average,
            ReviewCount: count,
            DataProvider: place.DataProvider);
    }

    public async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct) =>
        (await places.GetCategoriesAsync(ct)).Select(c => new CategoryDto(c.Id, c.Name)).ToList();

    public async Task<IReadOnlyList<TagDto>> GetPlaceTagsAsync(CancellationToken ct) =>
        (await places.GetPlaceTagCatalogAsync(ct)).Select(t => new TagDto(t.Id, t.Name)).ToList();

    public async Task<PageResult<PlaceSummaryDto>> ListSavedAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var userId = RequireMember();

        // Địa điểm đã lưu mà sau đó bị ẩn thì không hiện (BR-PLC-02).
        var rows = await places.GetSavedAsync(userId, PlaceStatus.Active, page.Skip, page.Take, ct);
        return new PageResult<PlaceSummaryDto>(
            await SummariesAsync(rows.Take(page.PageSize).ToList(), ct), page.Page, page.PageSize, rows.Count > page.PageSize);
    }

    /// <summary>Gọi lại khi đã lưu thì không lỗi.</summary>
    public async Task SaveAsync(Guid placeId, CancellationToken ct)
    {
        var userId = RequireMember();
        var place = await places.GetByIdAsync(placeId, ct);
        if (place is null || place.Status != PlaceStatus.Active)
        {
            throw NotFound();
        }

        if (await places.IsSavedAsync(userId, placeId, ct))
        {
            return;
        }

        places.AddSaved(new SavedPlace { UserId = userId, PlaceId = placeId });
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "pk_saved_places")
        {
            // Hai request lưu cùng lúc: đã lưu rồi, coi như thành công.
        }
    }

    /// <summary>Gọi lại khi chưa lưu thì không lỗi.</summary>
    public async Task UnsaveAsync(Guid placeId, CancellationToken ct)
    {
        var userId = RequireMember();
        await places.RemoveSavedAsync(userId, placeId, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>UC-PLC-03 chỉ dành cho Member.</summary>
    private Guid RequireMember()
    {
        if (currentUser.Role != Roles.Member || currentUser.UserId is not { } userId)
        {
            throw new ForbiddenException("PLC_MEMBER_ONLY", "Chức năng chỉ dành cho Member.");
        }

        return userId;
    }

    /// <summary>
    /// BR-PLC-20: quán nổi bật ở trang chủ theo hoạt động 30 ngày gần nhất: điểm = số lượt lưu + số review tốt (từ 4 sao, đang
    /// hiển thị); điểm cao trước. Chưa đủ số lượng thì thêm quán mới cập nhật. Chỉ địa điểm active. Từ 23/11/2026: trong mỗi
    /// nhóm (quán có hoạt động, rồi quán mới cập nhật), quán có ảnh thật (BR-PLC-24) xếp trước quán chỉ có ảnh minh họa.
    /// </summary>
    public async Task<IReadOnlyList<PlaceSummaryDto>> FeaturedAsync(int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, FeaturedMax);
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-FeaturedWindowDays);
        var active = await places.GetMostActiveAsync(since, GoodReviewRating, SocialAccess.VisibleAuthorStatuses, limit, ct);
        var chosen = active.Select(a => a.Place).ToList();
        if (chosen.Count < limit)
        {
            chosen.AddRange(await places.GetRecentlyUpdatedAsync(chosen.Select(p => p.Id).ToList(), limit - chosen.Count, ct));
        }

        return await SummariesAsync(chosen, ct);
    }

    public const int FeaturedWindowDays = 30;
    public const int GoodReviewRating = 4;
    public const int FeaturedMax = 20;

    /// <summary>Thẻ địa điểm kèm sao, số review (BR-PLC-19) và ảnh đầu tiên.</summary>
    internal async Task<IReadOnlyList<PlaceSummaryDto>> SummariesAsync(IReadOnlyList<Place> rows, CancellationToken ct)
    {
        var ids = rows.Select(p => p.Id).ToList();
        var stats = await places.GetReviewStatsAsync(ids, SocialAccess.VisibleAuthorStatuses, ct);
        var images = await places.GetFirstImagesAsync(ids, ct);
        return rows.Select(p => new PlaceSummaryDto(
            p.Id, p.Name, p.Address, p.Lat, p.Lng, p.Category?.Name, p.PriceMin, p.PriceMax,
            stats.TryGetValue(p.Id, out var s) ? s.Average : null, stats.TryGetValue(p.Id, out var c) ? c.Count : 0,
            urls.ResolveOrNull(images.GetValueOrDefault(p.Id)))).ToList();
    }

    internal static PlaceSummaryDto ToSummary(Place p) =>
        new(p.Id, p.Name, p.Address, p.Lat, p.Lng, p.Category?.Name, p.PriceMin, p.PriceMax);

    internal static NotFoundException NotFound() => new("PLC_NOT_FOUND", "Không tìm thấy địa điểm.");
}

internal static class Json
{
    public static JsonElement? Parse(string? json) =>
        json is null ? null : JsonDocument.Parse(json).RootElement.Clone();
}
