using FluentValidation;
using Lovespot.Business.Accounts;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Places;

/// <param name="FullName">Họ tên người đại diện quán.</param>
public sealed record CreateShopAccountRequest(string FullName, string PolicyVersion);

public sealed record ShopAccountDto(Guid UserId, string Email, string FullName, string Role, string Status);

public sealed record RegisterShopRequest(Guid PlaceId, string BusinessName, string LicenseNo);

/// <param name="DepositType">"per_booking" (cố định mỗi đơn) hoặc "per_person" (theo số người); bắt buộc khi bật cọc.</param>
/// <param name="DepositAmount">Mức tiền (VND), lớn hơn 0; bắt buộc khi bật cọc.</param>
public sealed record UpdateDepositRequest(bool DepositRequired, string? DepositType, int? DepositAmount);

/// <param name="Status">"pending", "approved" hoặc "rejected".</param>
/// <param name="PlaceStatus">Trạng thái địa điểm của quán: active, hidden (Staff ẩn, không nhận đơn mới – BR-PLC-16)…</param>
/// <param name="PlaceHiddenReason">Lý do Staff ẩn địa điểm, để Shop sửa thông tin (BR-PLC-16).</param>
/// <param name="RejectReason">Lý do Admin từ chối, chỉ có khi rejected (BR-PLC-12).</param>
public sealed record ShopDto(
    Guid Id,
    Guid PlaceId,
    string PlaceName,
    string PlaceAddress,
    string PlaceStatus,
    string? PlaceHiddenReason,
    string BusinessName,
    string LicenseNo,
    string Status,
    string? RejectReason,
    bool DepositRequired,
    string? DepositType,
    int? DepositAmount,
    DateTime? ApprovedAt,
    DateTime CreatedAt);

public sealed record AdminShopDto(
    Guid Id,
    string BusinessName,
    string LicenseNo,
    string Status,
    string? RejectReason,
    Guid PlaceId,
    string PlaceName,
    string PlaceAddress,
    string PlaceStatus,
    Guid OwnerUserId,
    string OwnerName,
    string OwnerEmail,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

/// <param name="Status">"pending" (mặc định), "approved" hoặc "rejected".</param>
public sealed record ListShopsQuery(string? Status = null, int Page = 1, int PageSize = 20);

public sealed class CreateShopAccountRequestValidator : AbstractValidator<CreateShopAccountRequest>
{
    public CreateShopAccountRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().Must(n => n.Trim().Length is > 0 and <= 100)
            .WithMessage("Họ tên từ 1 đến 100 ký tự.");
        RuleFor(x => x.PolicyVersion).NotEmpty().MaximumLength(50);
    }
}

public sealed class RegisterShopRequestValidator : AbstractValidator<RegisterShopRequest>
{
    public RegisterShopRequestValidator()
    {
        RuleFor(x => x.PlaceId).NotEmpty();
        RuleFor(x => x.BusinessName).Must(n => !string.IsNullOrWhiteSpace(n)).MaximumLength(200)
            .WithMessage("Cần tên doanh nghiệp (tối đa 200 ký tự).");
        RuleFor(x => x.LicenseNo).Must(n => !string.IsNullOrWhiteSpace(n)).MaximumLength(50)
            .WithMessage("Cần số giấy phép (tối đa 50 ký tự).");
    }
}

public sealed class UpdateDepositRequestValidator : AbstractValidator<UpdateDepositRequest>
{
    public UpdateDepositRequestValidator()
    {
        When(x => x.DepositRequired, () =>
        {
            RuleFor(x => x.DepositType).Must(t => t is ShopService.PerBooking or ShopService.PerPerson)
                .WithMessage("Cách tính cọc là per_booking hoặc per_person.");
            RuleFor(x => x.DepositAmount).NotNull().GreaterThan(0);
        });
    }
}

public sealed class ListShopsQueryValidator : AbstractValidator<ListShopsQuery>
{
    public ListShopsQueryValidator()
    {
        RuleFor(x => x.Status).Must(s => s is null or "pending" or "approved" or "rejected" or "closed")
            .WithMessage("Trạng thái là pending, approved, rejected hoặc closed.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public interface IShopService
{
    Task<ShopAccountDto> CreateAccountAsync(CreateShopAccountRequest request, CancellationToken ct);
    Task<ShopDto> RegisterAsync(RegisterShopRequest request, CancellationToken ct);
    Task<ShopDto> ResubmitAsync(RegisterShopRequest request, CancellationToken ct);
    Task<ShopDto> GetMineAsync(CancellationToken ct);
    Task<ShopDto> UpdateDepositAsync(UpdateDepositRequest request, CancellationToken ct);
    Task<PageResult<AdminShopDto>> ListAsync(ListShopsQuery query, CancellationToken ct);
    Task<AdminShopDto> ApproveAsync(Guid shopId, CancellationToken ct);
    Task<AdminShopDto> RejectAsync(Guid shopId, RejectRequest request, CancellationToken ct);
}

/// <summary>
/// Đăng ký Shop (BR-PLC-11): bước 1 tạo tài khoản Shop, bước 2 nhận quản lý một địa điểm có sẵn (UC-PLC-06).
/// Giữa hai bước, Shop không thấy quán của mình thì đề xuất địa điểm (BR-PLC-08).
/// Duyệt Shop chỉ Admin làm (UC-PLC-07, BR-PLC-03, BR-ADM-01). Cấu hình cọc: UC-PLC-08.
/// </summary>
public sealed class ShopService(
    IAccountRegistrar registrar,
    IShopRepository shops,
    IPlaceRepository places,
    IUserRepository users,
    ICurrentUser currentUser,
    INotifier notifier,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<CreateShopAccountRequest> accountValidator,
    IValidator<RegisterShopRequest> registerValidator,
    IValidator<UpdateDepositRequest> depositValidator,
    IValidator<ListShopsQuery> listValidator,
    IValidator<RejectRequest> rejectValidator) : IShopService
{
    internal const string PerBooking = "per_booking";
    internal const string PerPerson = "per_person";

    /// <summary>
    /// BR-PLC-11, BR-ACC-05: tài khoản Shop là tài khoản riêng (role = shop), tạo cho danh tính chưa có dòng users.
    /// BR-ACC-15: không khai giới tính, ngày sinh. BR-ACC-02: đồng ý chính sách. BR-AI-11: không gán gói.
    /// </summary>
    public async Task<ShopAccountDto> CreateAccountAsync(CreateShopAccountRequest request, CancellationToken ct)
    {
        await accountValidator.ValidateAndThrowAsync(request, ct);
        var user = await registrar.PrepareAsync(UserRole.Shop, request.FullName, request.PolicyVersion, ct);
        await registrar.SaveAsync(ct);
        return new ShopAccountDto(user.Id, user.Email, user.FullName, Roles.Shop, AccountStatuses.Active);
    }

    /// <summary>
    /// BR-PLC-03: nhận quản lý một địa điểm có sẵn (active), kèm tên doanh nghiệp và giấy phép; đơn ở trạng thái pending.
    /// BR-PLC-04, BR-PLC-09: địa điểm đã có Shop chờ duyệt hoặc đã duyệt thì không nhận được.
    /// Mỗi tài khoản Shop một đơn (ERD); bị từ chối thì nộp lại trên chính đơn đó.
    /// </summary>
    public async Task<ShopDto> RegisterAsync(RegisterShopRequest request, CancellationToken ct)
    {
        await registerValidator.ValidateAndThrowAsync(request, ct);
        var ownerId = currentUser.UserId!.Value;

        if (await shops.GetByOwnerAsync(ownerId, ct) is not null)
        {
            throw AlreadyRegistered();
        }

        await EnsurePlaceAvailableAsync(request.PlaceId, exceptShopId: null, ct);

        var shop = new Shop
        {
            OwnerUserId = ownerId,
            PlaceId = request.PlaceId,
            BusinessName = request.BusinessName.Trim(),
            LicenseNo = request.LicenseNo.Trim(),
            Status = ShopStatus.Pending,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        shops.Add(shop);
        await SaveShopAsync(ct);

        return await GetMineAsync(ct);
    }

    /// <summary>
    /// Nộp lại đơn bị từ chối trên chính dòng cũ, được đổi địa điểm; đơn về lại pending.
    /// Địa điểm mới vẫn phải active và chưa có Shop khác giữ chỗ (BR-PLC-09).
    /// </summary>
    public async Task<ShopDto> ResubmitAsync(RegisterShopRequest request, CancellationToken ct)
    {
        await registerValidator.ValidateAndThrowAsync(request, ct);
        var shop = await shops.GetByOwnerForUpdateAsync(currentUser.UserId!.Value, ct) ?? throw ShopNotFound();
        if (shop.Status != ShopStatus.Rejected)
        {
            throw new ConflictException("PLC_SHOP_NOT_REJECTED", "Chỉ nộp lại được đơn đã bị từ chối.");
        }

        await EnsurePlaceAvailableAsync(request.PlaceId, shop.Id, ct);

        shop.PlaceId = request.PlaceId;
        shop.BusinessName = request.BusinessName.Trim();
        shop.LicenseNo = request.LicenseNo.Trim();
        shop.Status = ShopStatus.Pending;
        shop.RejectReason = null;
        shop.ApprovedBy = null;
        shop.ApprovedAt = null;
        await SaveShopAsync(ct);

        return await GetMineAsync(ct);
    }

    /// <summary>Đơn đăng ký và Shop của tôi; đơn bị từ chối có lý do (BR-PLC-12).</summary>
    public async Task<ShopDto> GetMineAsync(CancellationToken ct)
    {
        var shop = await shops.GetByOwnerAsync(currentUser.UserId!.Value, ct) ?? throw ShopNotFound();
        var place = await places.GetByIdAsync(shop.PlaceId, ct);
        return ToDto(shop, place);
    }

    /// <summary>
    /// UC-PLC-08, BR-BKG-02: bật hoặc tắt cọc, cách tính, mức tiền. BR-PLC-14: Shop pending cũng cấu hình được.
    /// BR-BKG-03: mức cọc của từng đơn đã chốt lúc đặt, nên đổi cấu hình không ảnh hưởng đơn cũ.
    /// </summary>
    public async Task<ShopDto> UpdateDepositAsync(UpdateDepositRequest request, CancellationToken ct)
    {
        await depositValidator.ValidateAndThrowAsync(request, ct);
        var shop = await shops.GetByOwnerForUpdateAsync(currentUser.UserId!.Value, ct) ?? throw ShopNotFound();

        shop.DepositRequired = request.DepositRequired;
        shop.DepositType = request.DepositRequired
            ? request.DepositType == PerPerson ? DepositType.PerPerson : DepositType.PerBooking
            : null;
        shop.DepositAmount = request.DepositRequired ? request.DepositAmount : null;
        await unitOfWork.SaveChangesAsync(ct);

        return await GetMineAsync(ct);
    }

    public async Task<PageResult<AdminShopDto>> ListAsync(ListShopsQuery query, CancellationToken ct)
    {
        await listValidator.ValidateAndThrowAsync(query, ct);
        var status = query.Status switch
        {
            "approved" => ShopStatus.Approved,
            "rejected" => ShopStatus.Rejected,
            "closed" => ShopStatus.Closed,
            _ => ShopStatus.Pending,
        };
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await shops.ListAsync(status, page.Skip, page.Take, ct);
        return page.ToResult(rows, r => ToAdminDto(r.Shop, r.Place, r.Owner));
    }

    /// <summary>UC-PLC-07: duyệt rồi quán mới nhận đặt chỗ (BR-PLC-05). Địa điểm của đơn phải còn active.</summary>
    public async Task<AdminShopDto> ApproveAsync(Guid shopId, CancellationToken ct)
    {
        var shop = await GetPendingShopAsync(shopId, ct);
        var place = await places.GetByIdAsync(shop.PlaceId, ct);
        if (place is null || place.Status != PlaceStatus.Active)
        {
            throw new ConflictException("PLC_PLACE_NOT_ACTIVE", "Địa điểm của đơn không còn hoạt động.");
        }

        shop.Status = ShopStatus.Approved;
        shop.RejectReason = null;
        shop.ApprovedBy = currentUser.UserId;
        shop.ApprovedAt = clock.GetUtcNow().UtcDateTime;
        await NotifyOwnerAsync(shop, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return await GetAdminDtoAsync(shop, ct);
    }

    /// <summary>BR-PLC-12: từ chối bắt buộc có lý do. BR-PLC-09: địa điểm mở lại cho Shop khác.</summary>
    public async Task<AdminShopDto> RejectAsync(Guid shopId, RejectRequest request, CancellationToken ct)
    {
        await rejectValidator.ValidateAndThrowAsync(request, ct);
        var shop = await GetPendingShopAsync(shopId, ct);

        shop.Status = ShopStatus.Rejected;
        shop.RejectReason = request.Reason.Trim();
        await NotifyOwnerAsync(shop, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return await GetAdminDtoAsync(shop, ct);
    }

    private async Task EnsurePlaceAvailableAsync(Guid placeId, Guid? exceptShopId, CancellationToken ct)
    {
        var place = await places.GetByIdAsync(placeId, ct) ?? throw PlaceService.NotFound();
        if (place.Status != PlaceStatus.Active)
        {
            throw new ConflictException("PLC_PLACE_NOT_ACTIVE", "Chỉ nhận quản lý được địa điểm đang hoạt động.");
        }

        if (await shops.IsPlaceTakenAsync(placeId, exceptShopId, ShopRules.HoldingPlace, ct))
        {
            throw PlaceTaken();
        }
    }

    private async Task SaveShopAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        // Hai đơn cùng lúc vượt qua bước kiểm tra ở trên: unique index chặn lại.
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ux_shops_place_id_holding")
        {
            throw PlaceTaken();
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ix_shops_owner_user_id")
        {
            throw AlreadyRegistered();
        }
    }

    /// <summary>BR-PLC-10: Shop nhận thông báo kết quả duyệt đơn đăng ký Shop.</summary>
    private Task NotifyOwnerAsync(Shop shop, CancellationToken ct) =>
        notifier.NotifyAsync(
            shop.OwnerUserId, currentUser.UserId, NotificationType.ShopReviewResult, NotificationTargetType.Shop, shop.Id, ct);

    private async Task<Shop> GetPendingShopAsync(Guid shopId, CancellationToken ct)
    {
        var shop = await shops.GetForUpdateAsync(shopId, ct) ?? throw ShopNotFound();
        if (shop.Status != ShopStatus.Pending)
        {
            throw new ConflictException("PLC_SHOP_NOT_PENDING", "Đơn đăng ký đã được xử lý.");
        }

        return shop;
    }

    private async Task<AdminShopDto> GetAdminDtoAsync(Shop shop, CancellationToken ct)
    {
        var place = await places.GetByIdAsync(shop.PlaceId, ct);
        var owner = await users.GetAsync(shop.OwnerUserId, ct);
        return ToAdminDto(shop, place!, owner!);
    }

    private static ShopDto ToDto(Shop s, Place? place) => new(
        s.Id, s.PlaceId, place?.Name ?? string.Empty, place?.Address ?? string.Empty,
        place is null ? string.Empty : Naming.ToSnakeCase(place.Status.ToString()),
        place is { Status: PlaceStatus.Hidden } ? place.RejectReason : null, s.BusinessName, s.LicenseNo,
        Naming.ToSnakeCase(s.Status.ToString()), s.RejectReason, s.DepositRequired,
        s.DepositType is { } type ? Naming.ToSnakeCase(type.ToString()) : null, s.DepositAmount,
        s.ApprovedAt, s.CreatedAt);

    private static AdminShopDto ToAdminDto(Shop s, Place place, User owner) => new(
        s.Id, s.BusinessName, s.LicenseNo, Naming.ToSnakeCase(s.Status.ToString()), s.RejectReason,
        place.Id, place.Name, place.Address, Naming.ToSnakeCase(place.Status.ToString()),
        owner.Id, owner.FullName, owner.Email, s.CreatedAt, s.UpdatedAt);

    private static NotFoundException ShopNotFound() => new("PLC_SHOP_NOT_FOUND", "Không tìm thấy đơn đăng ký Shop.");

    private static ConflictException PlaceTaken() =>
        new("PLC_PLACE_TAKEN", "Địa điểm đã có Shop khác nhận quản lý hoặc đang chờ duyệt.");

    private static ConflictException AlreadyRegistered() =>
        new("PLC_SHOP_ALREADY_REGISTERED", "Tài khoản đã có đơn đăng ký Shop; đơn bị từ chối thì nộp lại.");
}

/// <summary>Quy tắc trạng thái Shop dùng chung.</summary>
public static class ShopRules
{
    /// <summary>
    /// BR-PLC-04, BR-PLC-09, BR-ACC-18: đơn đang chờ duyệt hoặc đã duyệt giữ địa điểm; bị từ chối hoặc đã đóng (tài khoản
    /// Shop tự xóa) thì địa điểm mở cho Shop khác. Khớp với unique index ux_shops_place_id_holding.
    /// </summary>
    public static readonly IReadOnlyCollection<ShopStatus> HoldingPlace = [ShopStatus.Pending, ShopStatus.Approved];

    public static bool HoldsPlace(ShopStatus status) => HoldingPlace.Contains(status);
}
