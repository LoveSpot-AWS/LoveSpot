using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Places;

// DTO là thứ duy nhất lớp Business trả lên lớp API; entity của Data Access không đi ra ngoài lớp này.

public sealed record PlaceSummaryDto(
    Guid Id,
    string Name,
    string Address,
    decimal Lat,
    decimal Lng,
    string? CategoryName,
    int? PriceMin,
    int? PriceMax);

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
    string? OpenHours);

public sealed record ListPlacesQuery(int? CategoryId, string? Q, int Page = 1, int PageSize = 20);

public sealed class ListPlacesQueryValidator : AbstractValidator<ListPlacesQuery>
{
    public ListPlacesQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
        RuleFor(x => x.Q).MaximumLength(100);
    }
}

public interface IPlaceService
{
    Task<PageResult<PlaceSummaryDto>> ListAsync(ListPlacesQuery query, CancellationToken ct);
    Task<PlaceDetailDto> GetAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// Mẫu đầu-cuối cho các module khác: UC-PLC-01 Xem bản đồ và địa điểm.
/// Quy tắc: Guest xem được (BR-ACC-01); chỉ hiện địa điểm active (BR-PLC-02).
/// </summary>
public sealed class PlaceService(IPlaceRepository places, IValidator<ListPlacesQuery> validator) : IPlaceService
{
    public async Task<PageResult<PlaceSummaryDto>> ListAsync(ListPlacesQuery query, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(query, ct);

        // Lấy dư một dòng để biết còn trang sau mà không cần COUNT(*).
        var rows = await places.SearchAsync(
            PlaceStatus.Active,
            query.CategoryId,
            query.Q,
            skip: (query.Page - 1) * query.PageSize,
            take: query.PageSize + 1,
            ct);

        var hasMore = rows.Count > query.PageSize;
        var items = rows.Take(query.PageSize).Select(ToSummary).ToList();

        return new PageResult<PlaceSummaryDto>(items, query.Page, query.PageSize, hasMore);
    }

    public async Task<PlaceDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var place = await places.GetByIdAsync(id, ct);

        // Địa điểm chưa duyệt hoặc đã ẩn coi như không tồn tại với người xem (BR-PLC-02).
        if (place is null || place.Status != PlaceStatus.Active)
        {
            throw new NotFoundException("PLC_NOT_FOUND", "Không tìm thấy địa điểm.");
        }

        return new PlaceDetailDto(
            place.Id, place.Name, place.Address, place.Lat, place.Lng, place.CategoryId,
            place.Category?.Name, place.PriceMin, place.PriceMax, place.Phone, place.OpenHours);
    }

    private static PlaceSummaryDto ToSummary(Place p) =>
        new(p.Id, p.Name, p.Address, p.Lat, p.Lng, p.Category?.Name, p.PriceMin, p.PriceMax);
}
