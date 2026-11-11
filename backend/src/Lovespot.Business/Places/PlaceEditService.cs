using System.Text.Json;
using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Places;

/// <param name="Status">"pending", "active", "hidden", "rejected".</param>
/// <param name="Source">"imported", "user", "shop".</param>
public sealed record AdminPlaceDto(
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
    string Status,
    string Source,
    IReadOnlyList<string> Images,
    IReadOnlyList<TagDto> Tags,
    PlaceShopDto? Shop,
    string? StatusReason,
    DateTime? UpdatedAt);

public sealed record AdminPlacesQuery(string? Status, string? Q, int Page = 1, int PageSize = 20);

/// <summary>
/// Staff, Admin sửa địa điểm (BR-PLC-15). Trường để trống (null) thì giữ nguyên. Phone, OpenHours gửi chuỗi rỗng hoặc
/// JSON null để xóa. TagIds, ImageUrls gửi thì thay toàn bộ danh sách.
/// </summary>
/// <param name="Status">"active" (hiện) hoặc "hidden" (ẩn). Địa điểm đang chờ duyệt, bị từ chối đi qua luồng duyệt đề xuất.</param>
/// <param name="HiddenReason">Bắt buộc khi Status = "hidden": Shop của quán nhận thông báo kèm lý do (BR-PLC-16).</param>
public sealed record UpdatePlaceRequest(
    string? Name,
    string? Address,
    decimal? Lat,
    decimal? Lng,
    int? CategoryId,
    int? PriceMin,
    int? PriceMax,
    JsonElement? OpenHours,
    string? Phone,
    IReadOnlyList<int>? TagIds,
    IReadOnlyList<string>? ImageUrls,
    string? Status,
    string? HiddenReason = null);

/// <summary>Shop đã duyệt sửa quán của mình (BR-PLC-15): giờ mở cửa, số điện thoại, ảnh. Quy ước như <see cref="UpdatePlaceRequest"/>.</summary>
public sealed record UpdateShopPlaceRequest(JsonElement? OpenHours, string? Phone, IReadOnlyList<string>? ImageUrls);

internal static class PlaceFieldRules
{
    public static bool IsHttpUrl(string? u) =>
        Uri.TryCreate(u, UriKind.Absolute, out var uri) && (uri.Scheme == "https" || uri.Scheme == "http");

    public static bool IsObjectOrNull(JsonElement? h) =>
        h is null || h.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Null;
}

public sealed class AdminPlacesQueryValidator : AbstractValidator<AdminPlacesQuery>
{
    public AdminPlacesQueryValidator()
    {
        RuleFor(x => x.Status).Must(s => s is null or "pending" or "active" or "hidden" or "rejected")
            .WithMessage("Trạng thái không hợp lệ.");
        RuleFor(x => x.Q).MaximumLength(100);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public sealed class UpdatePlaceRequestValidator : AbstractValidator<UpdatePlaceRequest>
{
    public UpdatePlaceRequestValidator()
    {
        RuleFor(x => x.Name).Must(n => n!.Trim().Length is > 0 and <= 200).When(x => x.Name is not null)
            .WithMessage("Tên từ 1 đến 200 ký tự.");
        RuleFor(x => x.Address).Must(a => a!.Trim().Length is > 0 and <= 500).When(x => x.Address is not null)
            .WithMessage("Địa chỉ từ 1 đến 500 ký tự.");
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
        RuleFor(x => x.CategoryId).GreaterThan(0);
        RuleFor(x => x.PriceMin).GreaterThanOrEqualTo(0);
        RuleFor(x => x.PriceMax).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.OpenHours).Must(PlaceFieldRules.IsObjectOrNull).WithMessage("Giờ mở cửa phải là một JSON object.");
        RuleFor(x => x.TagIds).Must(ids => ids!.Distinct().Count() == ids!.Count && ids!.Count <= 20)
            .When(x => x.TagIds is not null).WithMessage("Tag bị trùng hoặc quá 20 tag.");
        RuleFor(x => x.ImageUrls!.Count).LessThanOrEqualTo(10).When(x => x.ImageUrls is not null);
        RuleForEach(x => x.ImageUrls).NotEmpty().MaximumLength(500).Must(PlaceFieldRules.IsHttpUrl)
            .WithMessage("Ảnh phải là URL http hoặc https.");
        RuleFor(x => x.Status).Must(s => s is null or "active" or "hidden")
            .WithMessage("Chỉ đổi được giữa active (hiện) và hidden (ẩn).");
        RuleFor(x => x.HiddenReason).Must(r => !string.IsNullOrWhiteSpace(r)).When(x => x.Status == "hidden")
            .WithMessage("Ẩn địa điểm cần nhập lý do.");
        RuleFor(x => x.HiddenReason).MaximumLength(1000);
    }
}

public sealed class UpdateShopPlaceRequestValidator : AbstractValidator<UpdateShopPlaceRequest>
{
    public UpdateShopPlaceRequestValidator()
    {
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.OpenHours).Must(PlaceFieldRules.IsObjectOrNull).WithMessage("Giờ mở cửa phải là một JSON object.");
        RuleFor(x => x.ImageUrls!.Count).LessThanOrEqualTo(10).When(x => x.ImageUrls is not null);
        RuleForEach(x => x.ImageUrls).NotEmpty().MaximumLength(500).Must(PlaceFieldRules.IsHttpUrl)
            .WithMessage("Ảnh phải là URL http hoặc https.");
    }
}

public interface IPlaceEditService
{
    Task<PageResult<AdminPlaceDto>> ListAsync(AdminPlacesQuery query, CancellationToken ct);
    Task<AdminPlaceDto> GetAsync(Guid id, CancellationToken ct);
    Task<AdminPlaceDto> UpdateAsync(Guid id, UpdatePlaceRequest request, CancellationToken ct);
    Task<AdminPlaceDto> GetMyShopPlaceAsync(CancellationToken ct);
    Task<AdminPlaceDto> UpdateMyShopPlaceAsync(UpdateShopPlaceRequest request, CancellationToken ct);
}

/// <summary>
/// BR-PLC-15: Staff và Admin sửa mọi thông tin địa điểm và ẩn, hiện địa điểm. Shop đã duyệt tự sửa giờ mở cửa, số điện
/// thoại và ảnh của quán mình; tên, địa chỉ, tọa độ, danh mục phải qua Staff. Mọi thay đổi được trigger ghi nhật ký.
/// </summary>
public sealed class PlaceEditService(
    IPlaceRepository places,
    IShopRepository shops,
    IAdminRepository admin,
    INotifier notifier,
    IAuditActorScope auditActor,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IValidator<AdminPlacesQuery> queryValidator,
    IValidator<UpdatePlaceRequest> updateValidator,
    IValidator<UpdateShopPlaceRequest> shopValidator) : IPlaceEditService
{
    public async Task<PageResult<AdminPlaceDto>> ListAsync(AdminPlacesQuery query, CancellationToken ct)
    {
        await queryValidator.ValidateAndThrowAsync(query, ct);
        var page = new PageQuery(query.Page, query.PageSize);
        PlaceStatus? status = query.Status is null ? null : Enum.Parse<PlaceStatus>(query.Status, ignoreCase: true);
        var rows = await admin.SearchPlacesAsync(status, query.Q, page.Skip, page.Take, ct);
        var items = new List<AdminPlaceDto>();
        foreach (var p in rows.Take(page.PageSize))
        {
            items.Add(await ToDtoAsync(p, ct));
        }

        return new PageResult<AdminPlaceDto>(items, page.Page, page.PageSize, rows.Count > page.PageSize);
    }

    public async Task<AdminPlaceDto> GetAsync(Guid id, CancellationToken ct) =>
        await ToDtoAsync(await places.GetByIdAsync(id, ct) ?? throw PlaceService.NotFound(), ct);

    public async Task<AdminPlaceDto> UpdateAsync(Guid id, UpdatePlaceRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);
        var place = await places.GetForUpdateAsync(id, ct) ?? throw PlaceService.NotFound();

        if (request.CategoryId is { } categoryId && !await places.CategoryExistsAsync(categoryId, ct))
        {
            throw new AppException("PLC_INVALID_CATEGORY", "Danh mục không hợp lệ.");
        }

        var priceMin = request.PriceMin ?? place.PriceMin;
        var priceMax = request.PriceMax ?? place.PriceMax;
        if (priceMin is { } min && priceMax is { } max && max < min)
        {
            throw new AppException("PLC_INVALID_PRICE", "Giá cao nhất phải lớn hơn hoặc bằng giá thấp nhất.");
        }

        if (request.Status is { } status && !PlaceVisibility.CanToggle(place.Status))
        {
            throw new ConflictException(
                "PLC_STATUS_NOT_TOGGLEABLE", "Địa điểm đang chờ duyệt hoặc bị từ chối; xử lý qua luồng duyệt đề xuất.");
        }

        if (request.TagIds is { Count: > 0 } tagIds && await places.CountPlaceTagsAsync(tagIds, ct) != tagIds.Count)
        {
            throw new AppException("PLC_INVALID_TAG", "Tag không hợp lệ.");
        }

        if (request.Name is not null) place.Name = request.Name.Trim();
        if (request.Address is not null) place.Address = request.Address.Trim();
        if (request.Lat is { } lat) place.Lat = lat;
        if (request.Lng is { } lng) place.Lng = lng;
        if (request.CategoryId is { } cat) place.CategoryId = cat;
        place.PriceMin = priceMin;
        place.PriceMax = priceMax;
        if (request.Status is { } s)
        {
            await ChangeVisibilityAsync(place, s == "hidden" ? PlaceStatus.Hidden : PlaceStatus.Active, request.HiddenReason, ct);
        }

        ApplyContact(place, request.OpenHours, request.Phone);
        if (request.TagIds is not null) await places.ReplaceTagsAsync(id, request.TagIds.ToList(), ct);
        if (request.ImageUrls is not null) await places.ReplaceImagesAsync(id, request.ImageUrls, ct);

        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>BR-PLC-15, BR-PLC-16: Shop đã duyệt xem đủ thông tin quán mình, kể cả khi địa điểm đang bị ẩn (kèm lý do).</summary>
    public async Task<AdminPlaceDto> GetMyShopPlaceAsync(CancellationToken ct) =>
        await GetAsync((await GetApprovedShopAsync(ct)).PlaceId, ct);

    public async Task<AdminPlaceDto> UpdateMyShopPlaceAsync(UpdateShopPlaceRequest request, CancellationToken ct)
    {
        await shopValidator.ValidateAndThrowAsync(request, ct);
        var shop = await GetApprovedShopAsync(ct);

        var place = await places.GetForUpdateAsync(shop.PlaceId, ct) ?? throw PlaceService.NotFound();
        ApplyContact(place, request.OpenHours, request.Phone);
        if (request.ImageUrls is not null) await places.ReplaceImagesAsync(place.Id, request.ImageUrls, ct);

        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(place.Id, ct);
    }

    /// <summary>
    /// BR-PLC-16: ẩn địa điểm thì lưu lý do và Shop đã duyệt của quán nhận thông báo place_hidden; quán không nhận đơn mới
    /// (BookingService chỉ nhận đơn ở địa điểm active) nhưng các đơn đang mở vẫn xử lý bình thường. Hiện lại thì xóa lý do,
    /// không báo.
    /// </summary>
    private async Task ChangeVisibilityAsync(Place place, PlaceStatus target, string? reason, CancellationToken ct)
    {
        var notifyShop = PlaceVisibility.NotifiesShop(place.Status, target);
        place.Status = target;
        if (target == PlaceStatus.Hidden)
        {
            place.RejectReason = reason!.Trim();
            auditActor.WithReason(place.RejectReason);
        }
        else
        {
            place.RejectReason = null;
        }

        if (notifyShop && await shops.GetByPlaceAsync(place.Id, ShopStatus.Approved, ct) is { } shop)
        {
            await notifier.NotifyAsync(
                shop.OwnerUserId, null, NotificationType.PlaceHidden, NotificationTargetType.Place, place.Id, ct);
        }
    }

    private async Task<Shop> GetApprovedShopAsync(CancellationToken ct)
    {
        var shop = await shops.GetByOwnerAsync(currentUser.UserId!.Value, ct);
        return shop is { Status: ShopStatus.Approved }
            ? shop
            : throw new ForbiddenException("PLC_SHOP_NOT_APPROVED", "Chỉ Shop đã được duyệt mới xem, sửa được thông tin quán.");
    }

    private static void ApplyContact(Place place, JsonElement? openHours, string? phone)
    {
        if (openHours is { } hours)
        {
            place.OpenHours = hours.ValueKind == JsonValueKind.Null ? null : hours.GetRawText();
        }

        if (phone is not null)
        {
            place.Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        }
    }

    private async Task<AdminPlaceDto> ToDtoAsync(Place p, CancellationToken ct)
    {
        var images = await places.GetImagesAsync(p.Id, ct);
        var tags = await places.GetTagsAsync(p.Id, ct);
        var shop = await shops.GetByPlaceAsync(p.Id, ShopStatus.Approved, ct);
        return new AdminPlaceDto(
            p.Id, p.Name, p.Address, p.Lat, p.Lng, p.CategoryId, p.Category?.Name, p.PriceMin, p.PriceMax, p.Phone,
            Json.Parse(p.OpenHours), Naming.ToSnakeCase(p.Status.ToString()), Naming.ToSnakeCase(p.Source.ToString()),
            images.Select(i => i.Url).ToList(), tags.Select(t => new TagDto(t.Id, t.Name)).ToList(),
            shop is null ? null : new PlaceShopDto(shop.Id, shop.BusinessName),
            p.Status is PlaceStatus.Hidden or PlaceStatus.Rejected ? p.RejectReason : null, p.UpdatedAt);
    }
}

/// <summary>BR-PLC-15: ẩn, hiện chỉ áp dụng cho địa điểm đã duyệt (active, hidden).</summary>
public static class PlaceVisibility
{
    public static bool CanToggle(PlaceStatus current) => current is PlaceStatus.Active or PlaceStatus.Hidden;

    /// <summary>BR-PLC-16: chỉ báo Shop khi địa điểm đang hiện bị ẩn; hiện lại thì không báo.</summary>
    public static bool NotifiesShop(PlaceStatus current, PlaceStatus target) =>
        current == PlaceStatus.Active && target == PlaceStatus.Hidden;

    /// <summary>BR-PLC-05, BR-PLC-16: chỉ địa điểm active nhận đơn mới; đơn đang mở không phụ thuộc trạng thái địa điểm.</summary>
    public static bool AcceptsNewBookings(PlaceStatus status) => status == PlaceStatus.Active;
}
