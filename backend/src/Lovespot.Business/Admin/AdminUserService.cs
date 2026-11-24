using FluentValidation;
using Lovespot.Business.Accounts;
using Lovespot.Business.Common;
using Lovespot.Business.Moderation;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Admin;

public sealed record AdminUserDto(
    Guid Id,
    string Email,
    string FullName,
    string? Phone,
    string Role,
    string Status,
    DateTime CreatedAt);

public sealed record AdminCoupleDto(Guid Id, Guid PartnerId, DateTime? StartedAt);

public sealed record AdminSubscriptionDto(Guid Id, string PackageName, DateTime StartAt, DateTime? EndAt);

public sealed record AdminUserShopDto(Guid Id, string BusinessName, string Status, Guid PlaceId);

/// <param name="CognitoSub">Mã tài khoản đăng nhập, để đối chiếu với Cognito.</param>
public sealed record AdminUserDetailDto(
    Guid Id,
    string CognitoSub,
    string Email,
    string FullName,
    string? Phone,
    string? AvatarUrl,
    string? Bio,
    int? GenderId,
    DateOnly? BirthDate,
    string Role,
    string Status,
    DateTime? DeactivatedAt,
    DateTime CreatedAt,
    string? PolicyVersion,
    int ViolationCount,
    AdminSubscriptionDto? Subscription,
    AdminCoupleDto? Couple,
    AdminUserShopDto? Shop);

/// <param name="Role">member, shop, staff, admin.</param>
/// <param name="Status">active, deactivated, suspended, banned.</param>
public sealed record AdminUsersQuery(string? Q, string? Role, string? Status, int Page = 1, int PageSize = 20);

public sealed record CreateStaffRequest(string Email, string FullName);

public sealed record UpdateStaffRequest(string FullName);

public sealed class AdminUsersQueryValidator : AbstractValidator<AdminUsersQuery>
{
    public AdminUsersQueryValidator()
    {
        RuleFor(x => x.Q).MaximumLength(200);
        RuleFor(x => x.Role).Must(r => r is null || Roles.All.Contains(r)).WithMessage("Vai trò không hợp lệ.");
        RuleFor(x => x.Status).Must(s => s is null or AccountStatuses.Active or AccountStatuses.Deactivated
            or AccountStatuses.Suspended or AccountStatuses.Banned).WithMessage("Trạng thái không hợp lệ.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public sealed class CreateStaffRequestValidator : AbstractValidator<CreateStaffRequest>
{
    public CreateStaffRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(254).EmailAddress();
        RuleFor(x => x.FullName).Must(n => n?.Trim().Length is > 0 and <= 100).WithMessage("Họ tên từ 1 đến 100 ký tự.");
    }
}

public sealed class UpdateStaffRequestValidator : AbstractValidator<UpdateStaffRequest>
{
    public UpdateStaffRequestValidator()
    {
        RuleFor(x => x.FullName).Must(n => n?.Trim().Length is > 0 and <= 100).WithMessage("Họ tên từ 1 đến 100 ký tự.");
    }
}

public interface IAdminUserService
{
    Task<PageResult<AdminUserDto>> SearchAsync(AdminUsersQuery query, CancellationToken ct);
    Task<AdminUserDetailDto> GetAsync(Guid id, CancellationToken ct);
    Task<AdminUserDetailDto> CreateStaffAsync(CreateStaffRequest request, CancellationToken ct);
    Task<AdminUserDetailDto> UpdateStaffAsync(Guid id, UpdateStaffRequest request, CancellationToken ct);
    Task<AdminUserDetailDto> DisableStaffAsync(Guid id, CancellationToken ct);
    Task<AdminUserDetailDto> EnableStaffAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// UC-ADM-01, BR-ADM-01, BR-ADM-13. Admin tìm và xem mọi tài khoản; tạo, sửa, vô hiệu, mở lại Staff.
/// Trạng thái và vai trò của Member, Shop chỉ đổi qua quy trình nghiệp vụ (xử phạt, tự khóa), không sửa trực tiếp (BR-ADM-07).
/// </summary>
public sealed class AdminUserService(
    IAdminRepository admin,
    IUserRepository users,
    IShopRepository shops,
    ViolationCounter violations,
    IIdentityAdmin identityAdmin,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    IValidator<AdminUsersQuery> queryValidator,
    IValidator<CreateStaffRequest> createValidator,
    IValidator<UpdateStaffRequest> updateValidator) : IAdminUserService
{
    public async Task<PageResult<AdminUserDto>> SearchAsync(AdminUsersQuery query, CancellationToken ct)
    {
        await queryValidator.ValidateAndThrowAsync(query, ct);
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await admin.SearchUsersAsync(
            query.Q, ParseRole(query.Role), ParseStatus(query.Status), page.Skip, page.Take, ct);
        return page.ToResult(rows, u => new AdminUserDto(
            u.Id, u.Email, u.FullName, u.Phone, AccountContextResolver.ToRole(u.Role),
            AccountContextResolver.ToStatus(u.Status), u.CreatedAt));
    }

    public async Task<AdminUserDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var user = await users.GetAsync(id, ct) ?? throw UserNotFound();
        var now = clock.GetUtcNow().UtcDateTime;
        var consent = await users.GetLatestConsentAsync(id, ct);
        var subscription = await admin.GetCurrentSubscriptionAsync(id, now, ct);
        var couple = await admin.GetActiveCoupleOfAsync(id, ct);
        var shop = user.Role == UserRole.Shop ? await shops.GetByOwnerAsync(id, ct) : null;

        return new AdminUserDetailDto(
            user.Id, user.CognitoSub, user.Email, user.FullName, user.Phone, user.AvatarUrl, user.Bio, user.GenderId,
            user.BirthDate, AccountContextResolver.ToRole(user.Role), AccountContextResolver.ToStatus(user.Status),
            user.DeactivatedAt, user.CreatedAt, consent?.PolicyVersion,
            await violations.CountAsync(id, ct),
            subscription is { } s
                ? new AdminSubscriptionDto(s.Subscription.Id, s.PackageName, s.Subscription.StartAt, s.Subscription.EndAt)
                : null,
            couple is null ? null
                : new AdminCoupleDto(couple.Id, couple.User1Id == id ? couple.User2Id : couple.User1Id, couple.StartedAt),
            shop is null ? null
                : new AdminUserShopDto(shop.Id, shop.BusinessName, Naming.ToSnakeCase(shop.Status.ToString()), shop.PlaceId));
    }

    /// <summary>
    /// BR-ADM-13: tạo tài khoản đăng nhập ở Cognito (gửi mật khẩu tạm) rồi tạo dòng users vai trò staff với cognito_sub
    /// lấy từ kết quả. Lưu dòng users lỗi thì xóa tài khoản đăng nhập vừa tạo để không bị lệch.
    /// </summary>
    public async Task<AdminUserDetailDto> CreateStaffAsync(CreateStaffRequest request, CancellationToken ct)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);
        var email = request.Email.Trim().ToLowerInvariant();
        if (await users.EmailExistsAsync(email, ct))
        {
            throw EmailTaken();
        }

        string subject;
        try
        {
            subject = await identityAdmin.CreateUserAsync(email, request.FullName.Trim(), ct);
        }
        catch (IdentityUserExistsException)
        {
            throw new ConflictException("ADM_IDENTITY_EXISTS", "Email này đã có tài khoản đăng nhập.");
        }

        var user = new User
        {
            CognitoSub = subject,
            Email = email,
            FullName = request.FullName.Trim(),
            Role = UserRole.Staff,
            Status = UserStatus.Active,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        users.Add(user);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            await identityAdmin.DeleteUserAsync(subject, CancellationToken.None);
            if (DbErrors.UniqueViolation(ex) is "ix_users_email" or "ix_users_cognito_sub")
            {
                throw EmailTaken();
            }

            throw;
        }

        return await GetAsync(user.Id, ct);
    }

    public async Task<AdminUserDetailDto> UpdateStaffAsync(Guid id, UpdateStaffRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);
        var user = await GetStaffForUpdateAsync(id, ct);
        user.FullName = request.FullName.Trim();
        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>BR-ADM-13: Staff bị vô hiệu ở trạng thái deactivated, không tự mở khi đăng nhập; khóa luôn đăng nhập ở Cognito.</summary>
    public async Task<AdminUserDetailDto> DisableStaffAsync(Guid id, CancellationToken ct)
    {
        var user = await GetStaffForUpdateAsync(id, ct);
        if (user.Status != UserStatus.Deactivated)
        {
            user.Status = UserStatus.Deactivated;
            user.DeactivatedAt = clock.GetUtcNow().UtcDateTime;
            await unitOfWork.SaveChangesAsync(ct);
            await identityAdmin.DisableUserAsync(user.CognitoSub, ct);
        }

        return await GetAsync(id, ct);
    }

    public async Task<AdminUserDetailDto> EnableStaffAsync(Guid id, CancellationToken ct)
    {
        var user = await GetStaffForUpdateAsync(id, ct);
        if (user.Status == UserStatus.Deactivated)
        {
            user.Status = UserStatus.Active;
            user.DeactivatedAt = null;
            await unitOfWork.SaveChangesAsync(ct);
            await identityAdmin.EnableUserAsync(user.CognitoSub, ct);
        }

        return await GetAsync(id, ct);
    }

    /// <summary>BR-ADM-13: chỉ thao tác trên Staff; Admin không tạo, sửa, vô hiệu Admin khác và không tự vô hiệu mình.</summary>
    private async Task<User> GetStaffForUpdateAsync(Guid id, CancellationToken ct)
    {
        var user = await users.GetForUpdateAsync(id, ct) ?? throw UserNotFound();
        if (StaffManagementPolicy.Check(currentUser.UserId, user.Id, user.Role) is { } code)
        {
            throw code == StaffManagementPolicy.NotStaff
                ? new AppException(code, "Tài khoản này không phải Staff.")
                : new ForbiddenException(code, "Không thao tác trên tài khoản Admin.");
        }

        return user;
    }

    private static UserRole? ParseRole(string? role) => role switch
    {
        Roles.Member => UserRole.Member,
        Roles.Shop => UserRole.Shop,
        Roles.Staff => UserRole.Staff,
        Roles.Admin => UserRole.Admin,
        _ => null,
    };

    private static UserStatus? ParseStatus(string? status) => status switch
    {
        AccountStatuses.Active => UserStatus.Active,
        AccountStatuses.Deactivated => UserStatus.Deactivated,
        AccountStatuses.Suspended => UserStatus.Suspended,
        AccountStatuses.Banned => UserStatus.Banned,
        _ => null,
    };

    private static NotFoundException UserNotFound() => new("ADM_USER_NOT_FOUND", "Không tìm thấy tài khoản.");

    private static ConflictException EmailTaken() => new("ACC_EMAIL_TAKEN", "Email đã được dùng cho tài khoản khác.");
}

/// <summary>BR-ADM-13: Admin chỉ quản lý Staff; Admin khác và chính mình thì không.</summary>
public static class StaffManagementPolicy
{
    public const string NotStaff = "ADM_NOT_STAFF";
    public const string AdminProtected = "ADM_ADMIN_PROTECTED";

    /// <returns>Mã lỗi, hoặc null khi được phép.</returns>
    public static string? Check(Guid? actorId, Guid targetId, UserRole targetRole) =>
        targetRole == UserRole.Admin || actorId == targetId ? AdminProtected
        : targetRole != UserRole.Staff ? NotStaff
        : null;
}
