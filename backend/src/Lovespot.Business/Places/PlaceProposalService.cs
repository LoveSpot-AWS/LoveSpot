using System.Text.Json;
using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Places;

/// <param name="OpenHours">Giờ mở cửa dạng JSON object; cấu trúc chưa chốt cùng danh sách trường dữ liệu quán.</param>
/// <param name="ImageUrls">Phải để trống (BR-PLC-24): đề xuất quán không gửi kèm ảnh; ảnh được thêm sau khi quán được duyệt. Giữ trường để request cũ còn gửi nhận lỗi 400 rõ ràng.</param>
public sealed record ProposePlaceRequest(
    string Name,
    string Address,
    decimal Lat,
    decimal Lng,
    int CategoryId,
    int? PriceMin,
    int? PriceMax,
    JsonElement? OpenHours,
    string? Phone,
    IReadOnlyList<int>? TagIds,
    IReadOnlyList<string>? ImageUrls);

public sealed record RejectRequest(string Reason);

/// <param name="Source">"user" (Member đề xuất) hoặc "shop" (Shop đề xuất).</param>
/// <param name="Status">"pending", "active", "rejected" hoặc "hidden".</param>
/// <param name="ProposerName">Họ tên người đề xuất (hàng đợi duyệt của Staff); null khi tài khoản không còn.</param>
public sealed record PlaceProposalDto(
    Guid Id,
    string Name,
    string Address,
    decimal Lat,
    decimal Lng,
    int CategoryId,
    string? CategoryName,
    string Source,
    string Status,
    string? RejectReason,
    Guid? CreatedBy,
    DateTime CreatedAt,
    string? ProposerName = null);

public sealed class ProposePlaceRequestValidator : AbstractValidator<ProposePlaceRequest>
{
    public const string ProposalImagesNotAllowed = "Đề xuất quán không gửi kèm ảnh; ảnh được thêm sau khi quán được duyệt (BR-PLC-24).";

    public ProposePlaceRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Address).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
        RuleFor(x => x.CategoryId).GreaterThan(0);
        RuleFor(x => x.PriceMin).GreaterThanOrEqualTo(0);
        RuleFor(x => x.PriceMax).GreaterThanOrEqualTo(x => x.PriceMin ?? 0);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.OpenHours).Must(h => h!.Value.ValueKind == JsonValueKind.Object)
            .When(x => x.OpenHours is { ValueKind: not JsonValueKind.Null })
            .WithMessage("Giờ mở cửa phải là một JSON object.");
        RuleFor(x => x.TagIds).Must(ids => ids!.Distinct().Count() == ids!.Count && ids!.Count <= 20)
            .When(x => x.TagIds is not null).WithMessage("Tag bị trùng hoặc quá 20 tag.");
        // BR-PLC-24: Member đề xuất quán mới không gửi kèm ảnh; ảnh được thêm sau khi quán được duyệt.
        RuleFor(x => x.ImageUrls).Null().WithMessage(ProposalImagesNotAllowed);
    }
}

public sealed class RejectRequestValidator : AbstractValidator<RejectRequest>
{
    public RejectRequestValidator()
    {
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Cần nhập lý do.").MaximumLength(1000);
    }
}

public interface IPlaceProposalService
{
    Task<PlaceProposalDto> ProposeAsync(ProposePlaceRequest request, CancellationToken ct);
    Task<PageResult<PlaceProposalDto>> ListMineAsync(PageQuery page, CancellationToken ct);
    Task<PageResult<PlaceProposalDto>> ListPendingAsync(PageQuery page, CancellationToken ct);
    Task<PlaceProposalDto> ApproveAsync(Guid placeId, CancellationToken ct);
    Task<PlaceProposalDto> RejectAsync(Guid placeId, RejectRequest request, CancellationToken ct);
}

/// <summary>
/// UC-PLC-04 Đề xuất địa điểm (Member, Shop) và UC-PLC-05 Duyệt địa điểm đề xuất (Staff; Admin kế thừa).
/// BR-PLC-02: địa điểm đề xuất ở trạng thái pending, chỉ hiển thị sau khi Staff duyệt.
/// BR-PLC-08: Shop không thấy quán của mình thì đề xuất theo cách này. BR-PLC-10: từ chối thì kèm lý do; người đề xuất nhận thông báo kết quả duyệt.
/// </summary>
public sealed class PlaceProposalService(
    IPlaceRepository places,
    IUserRepository users,
    ICurrentUser currentUser,
    INotifier notifier,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<ProposePlaceRequest> proposeValidator,
    IValidator<RejectRequest> rejectValidator,
    IValidator<PageQuery> pageValidator) : IPlaceProposalService
{
    public async Task<PlaceProposalDto> ProposeAsync(ProposePlaceRequest request, CancellationToken ct)
    {
        await proposeValidator.ValidateAndThrowAsync(request, ct);
        var userId = currentUser.UserId!.Value;

        // UC-PLC-04: Member và Shop đề xuất được; source ghi rõ ai đề xuất.
        var source = currentUser.Role switch
        {
            Roles.Member => PlaceSource.User,
            Roles.Shop => PlaceSource.Shop,
            _ => throw new ForbiddenException("PLC_PROPOSE_NOT_ALLOWED", "Chỉ Member và Shop đề xuất được địa điểm."),
        };

        if (!await places.CategoryExistsAsync(request.CategoryId, ct))
        {
            throw new AppException("PLC_INVALID_CATEGORY", "Danh mục không hợp lệ.");
        }

        var tagIds = request.TagIds ?? [];
        if (tagIds.Count > 0 && await places.CountPlaceTagsAsync(tagIds.ToList(), ct) != tagIds.Count)
        {
            throw new AppException("PLC_INVALID_TAG", "Tag địa điểm không hợp lệ.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var place = new Place
        {
            Name = request.Name.Trim(),
            Address = request.Address.Trim(),
            Lat = request.Lat,
            Lng = request.Lng,
            CategoryId = request.CategoryId,
            PriceMin = request.PriceMin,
            PriceMax = request.PriceMax,
            OpenHours = request.OpenHours is { ValueKind: JsonValueKind.Object } hours ? hours.GetRawText() : null,
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            Source = source,
            Status = PlaceStatus.Pending,
            CreatedBy = userId,
            CreatedAt = now,
        };

        places.Add(place);
        places.AddTags(tagIds.Select(id => new PlaceTag { PlaceId = place.Id, TagId = id, CreatedAt = now }));
        await unitOfWork.SaveChangesAsync(ct);

        return await GetDtoAsync(place.Id, ct);
    }

    /// <summary>BR-PLC-02: địa điểm pending, rejected chỉ người đề xuất thấy, qua danh sách này.</summary>
    public async Task<PageResult<PlaceProposalDto>> ListMineAsync(PageQuery page, CancellationToken ct)
    {
        var me = UserFeatureGuard.RequireMemberOrShop(currentUser, "PLC_ROLE_NOT_ALLOWED");
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var rows = await places.GetProposedByAsync(me, page.Skip, page.Take, ct);
        return page.ToResult(rows, ToDto);
    }

    public async Task<PageResult<PlaceProposalDto>> ListPendingAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var rows = await places.GetProposalsAsync(PlaceStatus.Pending, page.Skip, page.Take, ct);
        var ids = rows.Where(r => r.CreatedBy is not null).Select(r => r.CreatedBy!.Value).Distinct().ToList();
        var names = ids.Count == 0 ? [] : (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id, u => u.FullName);
        return page.ToResult(rows, p => ToDto(p) with { ProposerName = p.CreatedBy is { } by ? names.GetValueOrDefault(by) : null });
    }

    public async Task<PlaceProposalDto> ApproveAsync(Guid placeId, CancellationToken ct)
    {
        var place = await GetPendingProposalAsync(placeId, ct);
        place.Status = PlaceStatus.Active;
        place.RejectReason = null;
        await NotifyProposerAsync(place, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return await GetDtoAsync(place.Id, ct);
    }

    /// <summary>BR-PLC-10: địa điểm bị từ chối chuyển sang rejected, kèm lý do người đề xuất xem được.</summary>
    public async Task<PlaceProposalDto> RejectAsync(Guid placeId, RejectRequest request, CancellationToken ct)
    {
        await rejectValidator.ValidateAndThrowAsync(request, ct);
        var place = await GetPendingProposalAsync(placeId, ct);
        place.Status = PlaceStatus.Rejected;
        place.RejectReason = request.Reason.Trim();
        await NotifyProposerAsync(place, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return await GetDtoAsync(place.Id, ct);
    }

    /// <summary>BR-PLC-10: người đề xuất nhận thông báo kết quả duyệt địa điểm (duyệt hoặc từ chối).</summary>
    private async Task NotifyProposerAsync(Place place, CancellationToken ct)
    {
        if (place.CreatedBy is { } proposer)
        {
            await notifier.NotifyAsync(
                proposer, currentUser.UserId, NotificationType.PlaceReviewResult, NotificationTargetType.Place, place.Id, ct);
        }
    }

    private async Task<Place> GetPendingProposalAsync(Guid placeId, CancellationToken ct)
    {
        var place = await places.GetForUpdateAsync(placeId, ct);
        if (place is null || place.Source == PlaceSource.Imported)
        {
            throw new NotFoundException("PLC_PROPOSAL_NOT_FOUND", "Không tìm thấy địa điểm đề xuất.");
        }

        if (place.Status != PlaceStatus.Pending)
        {
            throw new ConflictException("PLC_PROPOSAL_NOT_PENDING", "Đề xuất đã được xử lý.");
        }

        return place;
    }

    private async Task<PlaceProposalDto> GetDtoAsync(Guid placeId, CancellationToken ct) =>
        ToDto((await places.GetByIdAsync(placeId, ct))!);

    private static PlaceProposalDto ToDto(Place p) => new(
        p.Id, p.Name, p.Address, p.Lat, p.Lng, p.CategoryId, p.Category?.Name,
        Naming.ToSnakeCase(p.Source.ToString()), Naming.ToSnakeCase(p.Status.ToString()),
        p.Status == PlaceStatus.Rejected ? p.RejectReason : null, p.CreatedBy, p.CreatedAt);
}
