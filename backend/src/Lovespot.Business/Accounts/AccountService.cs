using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Accounts;

// ---------- DTO ----------

public sealed record GenderDto(int Id, string Name);

public sealed record InterestDto(int Id, string Name);

/// <param name="Type">"suspend" hoặc "ban".</param>
/// <param name="EndAt">Trống khi khóa vĩnh viễn.</param>
public sealed record RestrictionDto(string Type, string Reason, DateTime StartAt, DateTime? EndAt);

/// <param name="ProfileCompleted">false: chưa có dòng users, web chuyển sang màn hình hoàn tất hồ sơ.</param>
/// <param name="Reactivated">true khi lần đăng nhập này mở lại tài khoản tự khóa (BR-ACC-08).</param>
/// <param name="Restriction">Có khi tài khoản đang bị khóa: lý do và thời hạn cho màn hình giới hạn (BR-MOD-09).</param>
/// <param name="ConsentRequired">true: phải đồng ý phiên bản chính sách mới (BR-ADM-15) qua POST /api/me/consents.</param>
/// <param name="PolicyVersion">Phiên bản chính sách hiện hành, để web hiện đúng bản cần đồng ý.</param>
public sealed record SignInResultDto(
    bool ProfileCompleted, string? Status, bool Reactivated, RestrictionDto? Restriction,
    bool ConsentRequired = false, string? PolicyVersion = null);

/// <param name="Version">Phiên bản hiện hành; null khi môi trường chưa đặt.</param>
/// <param name="Url">Văn bản của phiên bản hiện hành; null khi chưa đặt.</param>
public sealed record PolicyDto(string? Version, string? Url);

public sealed record ConsentRequest(string PolicyVersion);

public sealed record ConsentDto(string PolicyVersion, DateTime ConsentedAt);

public sealed record AccountDto(
    Guid Id,
    string Email,
    string FullName,
    string? AvatarUrl,
    string? Bio,
    string? Phone,
    string Role,
    string Status,
    int? GenderId,
    DateOnly? BirthDate,
    IReadOnlyList<int> SeekingGenderIds,
    IReadOnlyList<InterestDto> Interests,
    string? PolicyVersion);

public sealed record CompleteProfileRequest(
    string FullName,
    DateOnly BirthDate,
    int GenderId,
    IReadOnlyList<int> SeekingGenderIds,
    IReadOnlyList<int>? InterestTagIds,
    string PolicyVersion);

/// <summary>
/// Trường để trống (null) thì giữ nguyên. AvatarUrl, Bio gửi chuỗi rỗng để xóa.
/// Không có ngày sinh và giới tính: quy tắc sửa hai trường này (BR-ACC-11) còn chờ duyệt.
/// </summary>
public sealed record UpdateProfileRequest(
    string? FullName,
    string? AvatarUrl,
    string? Bio,
    IReadOnlyList<int>? SeekingGenderIds,
    IReadOnlyList<int>? InterestTagIds);

/// <param name="CancelUpcomingBookings">Người dùng đồng ý hủy mọi đơn đặt chỗ sắp tới của mình (BR-ACC-06).</param>
public sealed record DeactivateRequest(bool CancelUpcomingBookings);

public sealed record DeactivateResultDto(int CancelledBookings);

/// <param name="CancelUpcomingBookings">Người dùng đồng ý hủy mọi đơn đặt chỗ sắp tới của mình (BR-ACC-09, BR-ACC-06).</param>
public sealed record DeleteAccountRequest(bool CancelUpcomingBookings);

public sealed record DeleteAccountResultDto(int CancelledBookings);

// ---------- Validation ----------

public sealed class CompleteProfileRequestValidator : AbstractValidator<CompleteProfileRequest>
{
    public CompleteProfileRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().Must(n => n.Trim().Length is > 0 and <= 100)
            .WithMessage("Họ tên từ 1 đến 100 ký tự.");
        RuleFor(x => x.GenderId).GreaterThan(0);
        RuleFor(x => x.SeekingGenderIds).NotEmpty().WithMessage("Chọn ít nhất một giới tính muốn tìm.");
        RuleFor(x => x.SeekingGenderIds).Must(Lists.Distinct).WithMessage("Giới tính muốn tìm bị trùng.");
        RuleFor(x => x.InterestTagIds).Must(Lists.DistinctOrNull).WithMessage("Sở thích bị trùng.");
        RuleFor(x => x.InterestTagIds!.Count).LessThanOrEqualTo(50).When(x => x.InterestTagIds is not null);
        RuleFor(x => x.PolicyVersion).NotEmpty().MaximumLength(50);
    }
}

public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.FullName).Must(n => n!.Trim().Length is > 0 and <= 100)
            .When(x => x.FullName is not null).WithMessage("Họ tên từ 1 đến 100 ký tự.");
        RuleFor(x => x.AvatarUrl).MaximumLength(500)
            .Must(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && (uri.Scheme == "https" || uri.Scheme == "http"))
            .When(x => !string.IsNullOrEmpty(x.AvatarUrl)).WithMessage("Ảnh đại diện phải là URL http hoặc https.");
        RuleFor(x => x.Bio).MaximumLength(1000);
        RuleFor(x => x.SeekingGenderIds).NotEmpty().When(x => x.SeekingGenderIds is not null)
            .WithMessage("Chọn ít nhất một giới tính muốn tìm.");
        RuleFor(x => x.SeekingGenderIds).Must(Lists.DistinctOrNull).WithMessage("Giới tính muốn tìm bị trùng.");
        RuleFor(x => x.InterestTagIds).Must(Lists.DistinctOrNull).WithMessage("Sở thích bị trùng.");
        RuleFor(x => x.InterestTagIds!.Count).LessThanOrEqualTo(50).When(x => x.InterestTagIds is not null);
    }
}

internal static class Lists
{
    public static bool Distinct(IReadOnlyList<int> ids) => ids.Distinct().Count() == ids.Count;

    public static bool DistinctOrNull(IReadOnlyList<int>? ids) => ids is null || Distinct(ids);
}

// ---------- Service ----------

public interface IAccountService
{
    Task<IReadOnlyList<GenderDto>> GetGendersAsync(CancellationToken ct);
    Task<IReadOnlyList<InterestDto>> GetInterestsAsync(CancellationToken ct);
    Task<PolicyDto> GetPolicyAsync(CancellationToken ct);
    Task<SignInResultDto> SignInAsync(CancellationToken ct);
    Task<AccountDto> CompleteProfileAsync(CompleteProfileRequest request, CancellationToken ct);
    Task<AccountDto> GetMeAsync(CancellationToken ct);
    Task<AccountDto> UpdateProfileAsync(UpdateProfileRequest request, CancellationToken ct);
    Task<DeactivateResultDto> DeactivateAsync(DeactivateRequest request, CancellationToken ct);
    Task<ConsentDto> ConsentAsync(ConsentRequest request, CancellationToken ct);
    Task RevokeConsentAsync(CancellationToken ct);
    Task<DeleteAccountResultDto> DeleteAsync(DeleteAccountRequest request, CancellationToken ct);
}

/// <summary>Module Accounts: UC-ACC-01 (phần backend), UC-ACC-02 (mở lại khi đăng nhập), UC-ACC-04, UC-ACC-06.</summary>
public sealed class AccountService(
    ICurrentUser currentUser,
    IUserRepository users,
    IAccountCatalogRepository catalog,
    ISystemSettings settings,
    IBillingRepository billing,
    IBookingRepository bookings,
    ISanctionRepository sanctions,
    IUnitOfWork unitOfWork,
    IAccountRegistrar registrar,
    IShopRepository shops,
    IRelationshipRepository relationships,
    IIdentityAdmin identityAdmin,
    IIdentifierHasher hasher,
    INotifier notifier,
    TimeProvider clock,
    IValidator<CompleteProfileRequest> completeValidator,
    IValidator<UpdateProfileRequest> updateValidator) : IAccountService
{
    /// <summary>"Đơn sắp tới" (BR-ACC-06): pending hoặc confirmed, giờ hẹn sau thời điểm hiện tại.</summary>
    private static readonly BookingStatus[] UpcomingStatuses = [BookingStatus.Pending, BookingStatus.Confirmed];

    private static readonly SanctionType[] LockingSanctions = [SanctionType.Suspend, SanctionType.Ban];

    public async Task<IReadOnlyList<GenderDto>> GetGendersAsync(CancellationToken ct) =>
        (await catalog.GetGendersAsync(ct)).Select(g => new GenderDto(g.Id, g.Name)).ToList();

    public async Task<IReadOnlyList<InterestDto>> GetInterestsAsync(CancellationToken ct) =>
        (await catalog.GetInterestTagsAsync(ct)).Select(t => new InterestDto(t.Id, t.Name)).ToList();

    /// <summary>BR-ACC-02, BR-ADM-15: phiên bản và URL văn bản chính sách hiện hành; Guest đọc được (màn hình đăng ký, đồng ý).</summary>
    public async Task<PolicyDto> GetPolicyAsync(CancellationToken ct) => new(
        await settings.GetOptionalAsync<string>(SettingKeys.PolicyVersion, ct),
        await settings.GetOptionalAsync<string>(SettingKeys.PolicyUrl, ct));

    /// <summary>
    /// Web gọi ngay sau mỗi lần đăng nhập. BR-ACC-08: tài khoản tự khóa được mở lại chỉ bằng cách đăng nhập lại.
    /// BR-MOD-09: tài khoản bị khóa vẫn đăng nhập được, thấy lý do và thời hạn.
    /// </summary>
    public async Task<SignInResultDto> SignInAsync(CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
        {
            return new SignInResultDto(ProfileCompleted: false, Status: null, Reactivated: false, Restriction: null);
        }

        var user = await users.GetForUpdateAsync(userId, ct) ?? throw AccountNotFound();
        var reactivated = false;
        var policyVersion = await settings.GetOptionalAsync<string>(SettingKeys.PolicyVersion, ct);
        var consent = await users.GetLatestConsentAsync(user.Id, ct);
        var consentRequired = policyVersion is not null && ConsentPolicy.IsRequired(user.Role, consent?.PolicyVersion, policyVersion);

        // BR-ADM-13: Staff bị Admin vô hiệu không tự mở khi đăng nhập. BR-ACC-17: chưa đồng ý chính sách (đã rút hoặc
        // có phiên bản mới) thì chưa mở; đồng ý lại (ConsentAsync) mới mở.
        if (ReactivationPolicy.ReactivatesOnSignIn(user.Role, user.Status) && !consentRequired)
        {
            user.Status = UserStatus.Active;
            user.DeactivatedAt = null;
            await unitOfWork.SaveChangesAsync(ct);
            reactivated = true;
        }

        RestrictionDto? restriction = null;
        if (user.Status is UserStatus.Suspended or UserStatus.Banned)
        {
            var sanction = await sanctions.GetLatestInEffectAsync(user.Id, LockingSanctions, clock.GetUtcNow().UtcDateTime, ct);
            if (sanction is not null)
            {
                restriction = new RestrictionDto(
                    sanction.Type == SanctionType.Ban ? "ban" : "suspend", sanction.Reason, sanction.StartAt, sanction.EndAt);
            }
        }

        return new SignInResultDto(
            true, AccountContextResolver.ToStatus(user.Status), reactivated, restriction, consentRequired, policyVersion);
    }

    /// <summary>
    /// Hoàn tất hồ sơ lần đầu: tạo dòng users vai trò Member (tài khoản Shop tạo ở bước Shop đăng ký, module Places).
    /// BR-ACC-14, BR-ACC-15: Member phải đủ 18 tuổi theo ngày sinh tự khai, bắt buộc có giới tính và ngày sinh.
    /// BR-ACC-02: lưu phiên bản chính sách và thời điểm đồng ý. BR-MAT-01: chọn một hoặc nhiều giới tính muốn tìm.
    /// BR-AI-03: gán gói Free.
    /// </summary>
    public async Task<AccountDto> CompleteProfileAsync(CompleteProfileRequest request, CancellationToken ct)
    {
        await completeValidator.ValidateAndThrowAsync(request, ct);

        // Kiểm tra danh tính, email, phiên bản chính sách; thêm users và consents (dùng chung với tài khoản Shop).
        var user = await registrar.PrepareAsync(UserRole.Member, request.FullName, request.PolicyVersion, ct);

        if (!AgePolicy.IsOldEnough(request.BirthDate, VietnamTime.Today(clock)))
        {
            throw new AppException("ACC_UNDERAGE", "Người dùng phải đủ 18 tuổi.");
        }

        await EnsureGendersExistAsync([request.GenderId, .. request.SeekingGenderIds], ct);
        var interestIds = request.InterestTagIds ?? [];
        await EnsureInterestsExistAsync(interestIds, ct);

        var freePackageId = await settings.GetRequiredAsync<int>(SettingKeys.FreePackageId, ct);
        var freePackage = await billing.GetPackageAsync(freePackageId, ct)
            ?? throw new AppException("SYS_SETTING_MISSING", "Không tìm thấy gói Free đã cấu hình.", statusCode: 500);

        var now = clock.GetUtcNow().UtcDateTime;
        user.GenderId = request.GenderId;
        user.BirthDate = request.BirthDate;
        await users.ReplaceSeekingGendersAsync(user.Id, request.SeekingGenderIds.ToList(), ct);
        await users.ReplaceInterestsAsync(user.Id, interestIds.ToList(), ct);
        billing.AddSubscription(new Subscription
        {
            UserId = user.Id,
            PackageId = freePackage.Id,
            StartAt = now,
            EndAt = freePackage.DurationDays is { } days ? now.AddDays(days) : null,
            Status = SubscriptionStatus.Active,
            CreatedAt = now,
        });

        await registrar.SaveAsync(ct);
        return await GetAccountAsync(user.Id, ct);
    }

    public Task<AccountDto> GetMeAsync(CancellationToken ct) => GetAccountAsync(RequireUserId(), ct);

    /// <summary>
    /// UC-ACC-04. BR-ACC-16: họ tên sửa tự do. BR-ACC-10: mọi thay đổi được trigger ghi nhật ký.
    /// BR-ACC-05: tài khoản Shop không tham gia ghép đôi nên không có giới tính muốn tìm.
    /// </summary>
    public async Task<AccountDto> UpdateProfileAsync(UpdateProfileRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);
        var user = await users.GetForUpdateAsync(RequireUserId(), ct) ?? throw AccountNotFound();
        EnsureMemberOrShop(user);

        if (request.SeekingGenderIds is not null)
        {
            if (user.Role == UserRole.Shop)
            {
                throw new AppException("ACC_SHOP_NO_MATCHING", "Tài khoản Shop không tham gia ghép đôi.");
            }

            await EnsureGendersExistAsync(request.SeekingGenderIds, ct);
            await users.ReplaceSeekingGendersAsync(user.Id, request.SeekingGenderIds.ToList(), ct);
        }

        if (request.InterestTagIds is not null)
        {
            await EnsureInterestsExistAsync(request.InterestTagIds, ct);
            await users.ReplaceInterestsAsync(user.Id, request.InterestTagIds.ToList(), ct);
        }

        if (request.FullName is not null)
        {
            user.FullName = request.FullName.Trim();
        }

        if (request.AvatarUrl is not null)
        {
            user.AvatarUrl = request.AvatarUrl.Length == 0 ? null : request.AvatarUrl;
        }

        if (request.Bio is not null)
        {
            user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
        }

        await unitOfWork.SaveChangesAsync(ct);
        return await GetAccountAsync(user.Id, ct);
    }

    /// <summary>
    /// UC-ACC-06. BR-ACC-06: điều kiện chặn, xem <see cref="DeactivationPolicy"/>; đơn sắp tới của mình bị hủy
    /// bởi người dùng: đơn pending được hoàn cọc (BR-BKG-07), đơn confirmed mất cọc (BR-BKG-08), việc hoàn cọc
    /// do khách và quán tự xử lý ngoài hệ thống.
    /// Shop của từng đơn bị hủy nhận thông báo booking_update (BR-BKG-13).
    /// BR-ACC-07: gói trả phí giữ nguyên tới hết hạn; hồ sơ, cuộc trò chuyện bị ẩn ở các module đọc chúng;
    /// Couple giữ nguyên (BR-MAT-16).
    /// </summary>
    public async Task<DeactivateResultDto> DeactivateAsync(DeactivateRequest request, CancellationToken ct)
    {
        var user = await users.GetForUpdateAsync(RequireUserId(), ct) ?? throw AccountNotFound();
        EnsureMemberOrShop(user);

        var now = clock.GetUtcNow().UtcDateTime;
        var cancelled = await CancelOwnBookingsForLeavingAsync(user, request.CancelUpcomingBookings, "tự khóa", now, ct);
        user.Status = UserStatus.Deactivated;
        user.DeactivatedAt = now;
        await unitOfWork.SaveChangesAsync(ct);

        return new DeactivateResultDto(cancelled);
    }

    /// <summary>
    /// UC-ACC-07, BR-ACC-09: xóa tài khoản. Điều kiện chặn và hủy đơn như tự khóa (BR-ACC-06). Hệ quả:
    /// Couple active kết thúc (end_reason account_deleted), người kia nhận couple_ended không nêu lý do (BR-MAT-16);
    /// gói đang dùng mất luôn, không hoàn tiền (subscriptions active → cancelled); giao dịch thanh toán giữ nguyên;
    /// thông tin cá nhân ẩn danh hóa, sở thích và giới tính muốn tìm bị xóa, dòng users đánh dấu xóa mềm; tài khoản
    /// đăng nhập ở Cognito bị xóa. Bài, bình luận, hồ sơ, cuộc trò chuyện của tài khoản đã xóa không còn hiển thị
    /// (truy vấn bỏ tài khoản đã xóa mềm). Nhật ký giữ nguyên dữ liệu cũ (BR-ADM-10).
    /// Gọi được cả khi đang bị chặn vì chưa đồng ý chính sách (BR-ACC-17).
    /// </summary>
    public async Task<DeleteAccountResultDto> DeleteAsync(DeleteAccountRequest request, CancellationToken ct)
    {
        var user = await users.GetForUpdateAsync(RequireUserId(), ct) ?? throw AccountNotFound();
        EnsureMemberOrShop(user);

        var now = clock.GetUtcNow().UtcDateTime;
        var cancelled = await CancelOwnBookingsForLeavingAsync(user, request.CancelUpcomingBookings, "xóa tài khoản", now, ct);

        if (await relationships.GetCoupleOfUserForUpdateAsync(user.Id, CoupleStatus.Active, ct) is { } couple)
        {
            CoupleRules.End(couple, CoupleEndReason.AccountDeleted, endedBy: user.Id, now);
            await notifier.NotifyAsync(
                CoupleRules.Partner(couple, user.Id), null, NotificationType.CoupleEnded, NotificationTargetType.Couple, couple.Id, ct);
        }

        foreach (var subscription in await billing.GetSubscriptionsForUpdateAsync(user.Id, SubscriptionStatus.Active, ct))
        {
            subscription.Status = SubscriptionStatus.Cancelled;
        }

        // BR-ACC-18: Shop tự xóa thì quán ngừng hoạt động (closed): không nhận đặt chỗ, địa điểm hiện như quán chưa có Shop
        // và mở cho Shop khác đăng ký nhận. Bài của quán ẩn theo tài khoản đã xóa.
        if (user.Role == UserRole.Shop && await shops.GetByOwnerForUpdateAsync(user.Id, ct) is { } shop)
        {
            shop.Status = ShopStatus.Closed;
        }

        // BR-ACC-19: tài khoản đang bị ban vĩnh viễn được tự xóa; chỉ giữ bản băm email, số điện thoại để chặn đăng ký lại.
        if (user.Status == UserStatus.Banned)
        {
            await users.AddBannedIdentifierIfMissingAsync(BannedIdentifierType.Email, hasher.HashEmail(user.Email), ct);
            if (!string.IsNullOrWhiteSpace(user.Phone))
            {
                await users.AddBannedIdentifierIfMissingAsync(BannedIdentifierType.Phone, hasher.HashPhone(user.Phone), ct);
            }
        }

        await users.ReplaceInterestsAsync(user.Id, [], ct);
        await users.ReplaceSeekingGendersAsync(user.Id, [], ct);
        var subject = user.CognitoSub;
        AccountAnonymizer.Anonymize(user, now);
        await unitOfWork.SaveChangesAsync(ct);

        // Sau khi đã lưu: xóa tài khoản đăng nhập để không đăng nhập lại được bằng danh tính cũ.
        await identityAdmin.DeleteUserAsync(subject, CancellationToken.None);
        return new DeleteAccountResultDto(cancelled);
    }

    /// <summary>
    /// UC-ACC-05, BR-ACC-02, BR-ACC-17: rút lại mọi lần đồng ý chính sách đang có hiệu lực. Sau đó tài khoản bị chặn như
    /// chưa đồng ý (ACC_CONSENT_REQUIRED): chỉ gọi được sign-in, GET /api/me, đồng ý lại, xóa tài khoản. Hồ sơ, bài, bình
    /// luận ẩn như tự khóa: tài khoản đang active chuyển sang deactivated; đang bị khóa thì giữ trạng thái khóa và ghi
    /// deactivated_at để hết khóa thì về deactivated (BR-MOD-20). Đồng ý lại thì mở (xem ConsentAsync).
    /// Gọi lại khi đã rút thì không lỗi.
    /// </summary>
    public async Task RevokeConsentAsync(CancellationToken ct)
    {
        var user = await users.GetForUpdateAsync(RequireUserId(), ct) ?? throw AccountNotFound();
        EnsureMemberOrShop(user);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var consent in await users.GetActiveConsentsForUpdateAsync(user.Id, ct))
        {
            consent.RevokedAt = now;
        }

        if (user.Status == UserStatus.Active)
        {
            user.Status = UserStatus.Deactivated;
        }

        user.DeactivatedAt ??= now;
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// BR-ACC-06 (dùng cho tự khóa và xóa tài khoản, BR-ACC-09): chặn khi còn thanh toán pending, khi là Shop còn đơn của
    /// khách sắp tới; đơn sắp tới của mình phải được đồng ý hủy. Đơn bị hủy bởi người dùng: pending hoàn cọc (BR-BKG-07),
    /// confirmed mất cọc (BR-BKG-08); Shop của từng đơn nhận booking_update (BR-BKG-13).
    /// </summary>
    /// <returns>Số đơn đã hủy.</returns>
    private async Task<int> CancelOwnBookingsForLeavingAsync(
        User user, bool agreedToCancel, string action, DateTime now, CancellationToken ct)
    {
        var ownUpcoming = await bookings.GetByUserForUpdateAsync(user.Id, UpcomingStatuses, now, ct);
        var facts = new DeactivationFacts(
            HasPendingPayment: await billing.HasPaymentWithStatusAsync(user.Id, PaymentStatus.Pending, ct),
            IsShop: user.Role == UserRole.Shop,
            ShopHasUpcomingCustomerBookings: user.Role == UserRole.Shop
                && await bookings.AnyForShopOwnerAsync(user.Id, UpcomingStatuses, now, ct),
            OwnUpcomingBookings: ownUpcoming.Count,
            AgreedToCancelOwnBookings: agreedToCancel);

        switch (DeactivationPolicy.Check(facts))
        {
            case DeactivationPolicy.PendingPayment:
                throw new ConflictException(DeactivationPolicy.PendingPayment, "Còn thanh toán gói đang chờ xử lý.");
            case DeactivationPolicy.ShopHasUpcomingBookings:
                throw new ConflictException(
                    DeactivationPolicy.ShopHasUpcomingBookings, "Quán còn đơn đặt chỗ của khách sắp tới.");
            case DeactivationPolicy.ConfirmCancelBookings:
                throw new ConflictException(
                    DeactivationPolicy.ConfirmCancelBookings,
                    $"Bạn có đơn đặt chỗ sắp tới; cần đồng ý hủy tất cả trước khi {action}.",
                    new Dictionary<string, object?> { ["upcomingBookings"] = ownUpcoming.Count });
        }

        foreach (var booking in ownUpcoming)
        {
            booking.Status = BookingStatus.Cancelled;
            booking.CancelledBy = BookingCancelledBy.User;
            booking.CancelledAt = now;
        }

        var owners = await shops.GetOwnerIdsAsync(ownUpcoming.Select(b => b.ShopId).Distinct().ToList(), ct);
        foreach (var booking in ownUpcoming)
        {
            if (owners.TryGetValue(booking.ShopId, out var ownerId))
            {
                await notifier.NotifyAsync(
                    ownerId, user.Id, NotificationType.BookingUpdate, NotificationTargetType.Booking, booking.Id, ct);
            }
        }

        return ownUpcoming.Count;
    }

    /// <summary>
    /// BR-ACC-02, BR-ADM-15: đồng ý phiên bản chính sách hiện hành; lưu phiên bản và thời điểm. Gọi lại khi đã đồng ý
    /// đúng phiên bản thì không thêm dòng mới. Tài khoản bị khóa cũng gọi được (để vào màn hình giới hạn).
    /// </summary>
    public async Task<ConsentDto> ConsentAsync(ConsentRequest request, CancellationToken ct)
    {
        var user = await users.GetForUpdateAsync(RequireUserId(), ct) ?? throw AccountNotFound();
        EnsureMemberOrShop(user);
        var current = await settings.GetRequiredAsync<string>(SettingKeys.PolicyVersion, ct);
        if (request.PolicyVersion != current)
        {
            throw new AppException(
                "ACC_POLICY_VERSION_MISMATCH", "Chính sách đã có phiên bản mới; hãy xem và đồng ý lại.",
                details: new Dictionary<string, object?> { ["currentVersion"] = current });
        }

        // BR-ACC-17, BR-ACC-08: tài khoản đang ẩn vì đã rút đồng ý (hoặc tự khóa rồi có phiên bản mới) thì đồng ý lại là mở.
        if (user.Status == UserStatus.Deactivated)
        {
            user.Status = UserStatus.Active;
            user.DeactivatedAt = null;
        }

        var latest = await users.GetLatestConsentAsync(user.Id, ct);
        if (latest is not null && latest.PolicyVersion == current)
        {
            await unitOfWork.SaveChangesAsync(ct);
            return new ConsentDto(latest.PolicyVersion, latest.CreatedAt);
        }

        var consent = new Consent { UserId = user.Id, PolicyVersion = current, CreatedAt = clock.GetUtcNow().UtcDateTime };
        users.AddConsent(consent);
        await unitOfWork.SaveChangesAsync(ct);
        return new ConsentDto(consent.PolicyVersion, consent.CreatedAt);
    }

    private async Task<AccountDto> GetAccountAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.GetAsync(userId, ct) ?? throw AccountNotFound();
        var seeking = await users.GetSeekingGenderIdsAsync(userId, ct);
        var interests = await users.GetInterestsAsync(userId, ct);
        var consent = await users.GetLatestConsentAsync(userId, ct);

        return new AccountDto(
            user.Id, user.Email, user.FullName, user.AvatarUrl, user.Bio, user.Phone,
            AccountContextResolver.ToRole(user.Role), AccountContextResolver.ToStatus(user.Status),
            user.GenderId, user.BirthDate, seeking,
            interests.Select(t => new InterestDto(t.Id, t.Name)).ToList(),
            consent?.PolicyVersion);
    }

    private async Task EnsureGendersExistAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var distinct = ids.Distinct().ToList();
        if (await catalog.CountGendersAsync(distinct, ct) != distinct.Count)
        {
            throw new AppException("ACC_INVALID_GENDER", "Giới tính không hợp lệ.");
        }
    }

    private async Task EnsureInterestsExistAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count > 0 && await catalog.CountInterestTagsAsync(ids, ct) != ids.Count)
        {
            throw new AppException("ACC_INVALID_INTEREST", "Sở thích không hợp lệ.");
        }
    }

    /// <summary>UC-ACC-04, UC-ACC-06 chỉ dành cho Member và Shop.</summary>
    private static void EnsureMemberOrShop(User user)
    {
        if (user.Role is not (UserRole.Member or UserRole.Shop))
        {
            throw new ForbiddenException("ACC_ROLE_NOT_ALLOWED", "Chức năng chỉ dành cho Member và Shop.");
        }
    }

    private Guid RequireUserId() =>
        currentUser.UserId ?? throw new ForbiddenException("ACC_PROFILE_REQUIRED", "Cần hoàn tất hồ sơ trước.");

    private static NotFoundException AccountNotFound() => new("ACC_NOT_FOUND", "Không tìm thấy tài khoản.");
}
