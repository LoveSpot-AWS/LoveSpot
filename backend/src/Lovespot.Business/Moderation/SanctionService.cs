using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Moderation;

/// <summary>Người xử lý: Staff hoặc Admin (lớp API đã chặn); một số việc chỉ Admin (BR-MOD-03, BR-MOD-05, BR-MOD-10).</summary>
public sealed class ModerationAccess(ICurrentUser currentUser)
{
    public Guid UserId => currentUser.UserId!.Value;

    public bool IsAdmin => currentUser.Role == Roles.Admin;

    public void RequireAdmin(string message)
    {
        if (!IsAdmin)
        {
            throw new ForbiddenException("MOD_ADMIN_ONLY", message);
        }
    }

    public static long UserLock(Guid userId) => PairLock.Key("moderation-user", userId, userId);
}

/// <summary>
/// Ra quyết định, gỡ xử phạt, và giữ trạng thái tài khoản khớp với các xử phạt đang hiệu lực.
/// Gọi bên trong transaction đã giữ khóa người bị xử phạt (<see cref="ModerationAccess.UserLock"/>).
/// </summary>
public sealed class SanctionManager(
    ModerationAccess access,
    IModerationRepository moderation,
    IUserRepository users,
    IRelationshipRepository relationships,
    IBookingRepository bookings,
    IShopRepository shops,
    INotifier notifier,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public static readonly SanctionType[] Locking = [SanctionType.Suspend, SanctionType.Ban];
    private static readonly BookingStatus[] OpenBookings = [BookingStatus.Pending, BookingStatus.Confirmed];

    /// <summary>
    /// BR-MOD-03: cảnh cáo, khóa có thời hạn do Staff quyết; ban vĩnh viễn chỉ Admin. BR-MOD-05: loại lỗi mặc định ban
    /// (rất nghiêm trọng) thì chuyển Admin. Khóa: tài khoản suspended; ban: banned và áp dụng BR-MOD-18.
    /// Người bị xử phạt nhận thông báo "sanction" (UC-MOD-03).
    /// </summary>
    public async Task<UserSanction> IssueAsync(Guid userId, SanctionRequest request, Guid? reportId, CancellationToken ct)
    {
        var violation = await moderation.GetViolationTypeAsync(request.ViolationTypeId, ct)
            ?? throw new AppException("MOD_INVALID_VIOLATION", "Loại lỗi không hợp lệ.");
        var type = ParseType(request.Type!);
        if (type == SanctionType.Ban || violation.DefaultAction == SanctionType.Ban)
        {
            access.RequireAdmin("Ban vĩnh viễn và loại lỗi rất nghiêm trọng chỉ Admin xử lý (BR-MOD-03, BR-MOD-05).");
        }

        var user = await users.GetForUpdateAsync(userId, ct)
            ?? throw new NotFoundException("MOD_USER_NOT_FOUND", "Không tìm thấy tài khoản bị xử phạt.");
        if (user.Role is not (UserRole.Member or UserRole.Shop))
        {
            throw new AppException("MOD_CANNOT_SANCTION", "Chỉ xử phạt được tài khoản Member hoặc Shop.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var sanction = new UserSanction
        {
            UserId = user.Id,
            ViolationTypeId = violation.Id,
            ReportId = reportId,
            Type = type,
            Reason = request.Reason!.Trim(),
            IssuedBy = access.UserId,
            StartAt = now,
            EndAt = type == SanctionType.Suspend ? now.AddDays(request.DurationDays!.Value) : null,
            CreatedAt = now,
        };
        moderation.AddSanction(sanction);

        switch (type)
        {
            case SanctionType.Suspend when user.Status != UserStatus.Banned:
                user.Status = UserStatus.Suspended;
                break;
            case SanctionType.Ban:
                user.Status = UserStatus.Banned;
                await ApplyBanAsync(user, now, ct);
                break;
        }

        await notifier.NotifyAsync(user.Id, null, NotificationType.Sanction, NotificationTargetType.Sanction, sanction.Id, ct);
        return sanction;
    }

    /// <summary>
    /// BR-MOD-07: gỡ xử phạt ghi thời điểm, người gỡ, loại gỡ (Xử sai hoặc Gỡ sớm) và lý do; giữ nguyên quyết định gốc.
    /// Ban chỉ Admin gỡ.
    /// Tài khoản về active nếu không còn khóa hoặc ban nào đang hiệu lực. Hậu quả của ban (Couple, đơn) không khôi phục.
    /// </summary>
    public async Task LiftAsync(UserSanction sanction, SanctionLiftType liftType, string reason, CancellationToken ct)
    {
        if (sanction.LiftedAt is not null)
        {
            throw new ConflictException("MOD_ALREADY_LIFTED", "Xử phạt đã được gỡ.");
        }

        if (sanction.Type == SanctionType.Ban)
        {
            access.RequireAdmin("Chỉ Admin gỡ ban vĩnh viễn.");
        }

        sanction.LiftedAt = clock.GetUtcNow().UtcDateTime;
        sanction.LiftedBy = access.UserId;
        sanction.LiftReason = reason.Trim();
        sanction.LiftType = liftType;
        await unitOfWork.SaveChangesAsync(ct);
        await RecomputeStatusAsync(sanction.UserId, ct);
    }

    /// <summary>Trạng thái tài khoản theo các xử phạt đang hiệu lực: ban, rồi khóa, không còn thì active.</summary>
    public async Task RecomputeStatusAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.GetForUpdateAsync(userId, ct);
        if (user is null)
        {
            return;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (await moderation.AnyInEffectAsync(userId, [SanctionType.Ban], now, ct))
        {
            user.Status = UserStatus.Banned;
        }
        else if (await moderation.AnyInEffectAsync(userId, [SanctionType.Suspend], now, ct))
        {
            user.Status = UserStatus.Suspended;
        }
        else if (user.Status is UserStatus.Suspended or UserStatus.Banned)
        {
            user.Status = StatusAfterLocksEnd(user);
        }
    }

    /// <summary>
    /// BR-MOD-20: hết khóa (hết hạn, gỡ sớm, kháng nghị được chấp nhận) thì trở về trạng thái trước khi bị khóa.
    /// Không thêm cột: deactivated_at còn giá trị nghĩa là người dùng đã tự khóa trước đó, vì xử phạt không xóa nó và
    /// chỉ đăng nhập lại từ trạng thái deactivated (BR-ACC-08) mới xóa nó.
    /// </summary>
    public static UserStatus StatusAfterLocksEnd(User user) =>
        user.DeactivatedAt is null ? UserStatus.Active : UserStatus.Deactivated;

    /// <summary>
    /// BR-MOD-18, BR-MAT-16: Couple kết thúc (lý do banned), người kia nhận couple_ended không nêu lý do; đơn pending, confirmed
    /// chưa tới giờ của người bị ban (là khách hoặc là Shop) tự hủy bởi hệ thống, bên kia nhận booking_update; cọc do hai bên
    /// thỏa thuận (depositNote by_agreement); không tính vào cờ Shop hủy đơn (BR-BKG-16).
    /// </summary>
    private async Task ApplyBanAsync(User user, DateTime now, CancellationToken ct)
    {
        if (await relationships.GetCoupleOfUserForUpdateAsync(user.Id, CoupleStatus.Active, ct) is { } couple)
        {
            CoupleRules.End(couple, CoupleEndReason.Banned, endedBy: null, now);
            await notifier.NotifyAsync(
                CoupleRules.Partner(couple, user.Id), null, NotificationType.CoupleEnded, NotificationTargetType.Couple, couple.Id, ct);
        }

        var asCustomer = await bookings.GetByUserForUpdateAsync(user.Id, OpenBookings, now, ct);
        var owners = asCustomer.Count == 0
            ? new Dictionary<Guid, Guid>()
            : await shops.GetOwnerIdsAsync(asCustomer.Select(b => b.ShopId).Distinct().ToList(), ct);
        foreach (var booking in asCustomer)
        {
            CancelBySystem(booking, now);
            if (owners.TryGetValue(booking.ShopId, out var ownerId))
            {
                await NotifyBookingAsync(ownerId, booking, ct);
            }
        }

        if (user.Role == UserRole.Shop && await shops.GetByOwnerAsync(user.Id, ct) is { } shop)
        {
            foreach (var booking in await bookings.GetByShopForUpdateAsync(shop.Id, OpenBookings, now, ct))
            {
                CancelBySystem(booking, now);
                await NotifyBookingAsync(booking.UserId, booking, ct);
            }
        }
    }

    private static void CancelBySystem(Booking booking, DateTime now)
    {
        booking.Status = BookingStatus.Cancelled;
        booking.CancelledBy = BookingCancelledBy.System;
        booking.CancelledAt = now;
    }

    private Task NotifyBookingAsync(Guid recipient, Booking booking, CancellationToken ct) =>
        notifier.NotifyAsync(recipient, null, NotificationType.BookingUpdate, NotificationTargetType.Booking, booking.Id, ct);

    public static SanctionType ParseType(string type) => type switch
    {
        "warning" => SanctionType.Warning,
        "suspend" => SanctionType.Suspend,
        _ => SanctionType.Ban,
    };

    public static bool InEffect(UserSanction s, DateTime now) => s.LiftedAt is null && s.StartAt <= now && (s.EndAt is null || s.EndAt > now);

    public async Task<IReadOnlyList<SanctionDto>> ToDtosAsync(IReadOnlyList<UserSanction> sanctions, CancellationToken ct)
    {
        if (sanctions.Count == 0)
        {
            return [];
        }

        var violations = (await moderation.ListViolationTypesAsync(ct)).ToDictionary(v => v.Id, v => v.Name);
        var appeals = await moderation.ListAppealsOfSanctionsAsync(sanctions.Select(s => s.Id).ToList(), ct);
        var now = clock.GetUtcNow().UtcDateTime;
        return sanctions.Select(s =>
        {
            var own = appeals.Where(a => a.SanctionId == s.Id).Select(ToDto).ToList();
            return new SanctionDto(
                s.Id, s.UserId, s.ViolationTypeId, violations.GetValueOrDefault(s.ViolationTypeId, string.Empty),
                Naming.ToSnakeCase(s.Type.ToString()), s.Reason, s.ReportId, s.StartAt, s.EndAt, s.LiftedAt, s.LiftReason,
                s.LiftType is { } lt ? Naming.ToSnakeCase(lt.ToString()) : null,
                InEffect(s, now), own.Count, own);
        }).ToList();
    }

    public static AppealDto ToDto(Appeal a) => new(
        a.Id, a.SanctionId, a.UserId, a.Content, Naming.ToSnakeCase(a.Status.ToString()), a.Response, a.CreatedAt, a.HandledAt);
}

public interface ISanctionService
{
    Task<IReadOnlyList<SanctionDto>> ListMineAsync(CancellationToken ct);
    Task<IReadOnlyList<SanctionDto>> ListOfUserAsync(Guid userId, CancellationToken ct);
    Task<SanctionDto> IssueDirectAsync(Guid userId, SanctionRequest request, CancellationToken ct);
    Task<SanctionDto> LiftAsync(Guid sanctionId, LiftSanctionRequest request, CancellationToken ct);
    Task<IReadOnlyList<ViolationTypeDto>> ListViolationTypesAsync(CancellationToken ct);
    Task<ViolationTypeDto> CreateViolationTypeAsync(CreateViolationTypeRequest request, CancellationToken ct);
    Task<ViolationTypeDto> UpdateViolationTypeAsync(int id, UpdateViolationTypeRequest request, CancellationToken ct);
}

/// <summary>UC-MOD-03, UC-MOD-04, UC-MOD-05; danh mục loại lỗi (Admin, BR-MOD-15).</summary>
public sealed class SanctionService(
    ICurrentUser currentUser,
    ModerationAccess access,
    SanctionManager manager,
    IModerationRepository moderation,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    IValidator<SanctionRequest> sanctionValidator,
    IValidator<LiftSanctionRequest> liftValidator,
    IValidator<CreateViolationTypeRequest> createTypeValidator,
    IValidator<UpdateViolationTypeRequest> updateTypeValidator) : ISanctionService
{
    /// <summary>BR-MOD-09: màn hình giới hạn thấy lý do, thời hạn và kháng nghị của mình.</summary>
    public async Task<IReadOnlyList<SanctionDto>> ListMineAsync(CancellationToken ct) =>
        await manager.ToDtosAsync(await moderation.ListSanctionsOfUserAsync(UserFeatureGuard.RequireMemberOrShop(currentUser, "MOD_ROLE_NOT_ALLOWED"), ct), ct);

    /// <summary>BR-MOD-07: lịch sử xử phạt không bị xóa.</summary>
    public async Task<IReadOnlyList<SanctionDto>> ListOfUserAsync(Guid userId, CancellationToken ct) =>
        await manager.ToDtosAsync(await moderation.ListSanctionsOfUserAsync(userId, ct), ct);

    /// <summary>
    /// Xử phạt trực tiếp, không qua báo cáo (UC-MOD-03, UC-MOD-04): chỉ Admin. BR-MOD-21: Staff chỉ xử phạt khi xử lý một báo cáo
    /// hoặc cờ hệ thống (POST /api/admin/reports/{id}/resolve), để mọi xử phạt của Staff có bằng chứng đi kèm.
    /// </summary>
    public async Task<SanctionDto> IssueDirectAsync(Guid userId, SanctionRequest request, CancellationToken ct)
    {
        if (!access.IsAdmin)
        {
            throw new ForbiddenException(
                "MOD_REPORT_REQUIRED", "Staff chỉ xử phạt khi xử lý một báo cáo hoặc cờ hệ thống (BR-MOD-21).");
        }

        await sanctionValidator.ValidateAndThrowAsync(request, ct);
        UserSanction sanction = null!;
        await locks.RunAsync(ModerationAccess.UserLock(userId), async c =>
            sanction = await manager.IssueAsync(userId, request, reportId: null, c), ct);
        return (await manager.ToDtosAsync([sanction], ct))[0];
    }

    public async Task<SanctionDto> LiftAsync(Guid sanctionId, LiftSanctionRequest request, CancellationToken ct)
    {
        await liftValidator.ValidateAndThrowAsync(request, ct);
        var snapshot = await moderation.GetSanctionAsync(sanctionId, ct)
            ?? throw new NotFoundException("MOD_SANCTION_NOT_FOUND", "Không tìm thấy xử phạt.");
        UserSanction sanction = null!;
        await locks.RunAsync(ModerationAccess.UserLock(snapshot.UserId), async c =>
        {
            sanction = (await moderation.GetSanctionForUpdateAsync(sanctionId, c))!;
            await manager.LiftAsync(sanction, SanctionRules.ParseLiftType(request.LiftType!), request.Reason!, c);
        }, ct);
        return (await manager.ToDtosAsync([sanction], ct))[0];
    }

    public async Task<IReadOnlyList<ViolationTypeDto>> ListViolationTypesAsync(CancellationToken ct) =>
        (await moderation.ListViolationTypesAsync(ct)).Select(ToDto).ToList();

    public async Task<ViolationTypeDto> CreateViolationTypeAsync(CreateViolationTypeRequest request, CancellationToken ct)
    {
        await createTypeValidator.ValidateAndThrowAsync(request, ct);
        access.RequireAdmin("Chỉ Admin quản lý danh mục loại lỗi.");
        var type = new ViolationType
        {
            Name = request.Name!.Trim(),
            Severity = Enum.Parse<ViolationSeverity>(request.Severity!, ignoreCase: true),
            DefaultAction = SanctionManager.ParseType(request.DefaultAction!),
        };
        moderation.AddViolationType(type);
        await SaveTypeAsync(ct);
        return ToDto(type);
    }

    public async Task<ViolationTypeDto> UpdateViolationTypeAsync(int id, UpdateViolationTypeRequest request, CancellationToken ct)
    {
        await updateTypeValidator.ValidateAndThrowAsync(request, ct);
        access.RequireAdmin("Chỉ Admin quản lý danh mục loại lỗi.");
        var type = await moderation.GetViolationTypeForUpdateAsync(id, ct)
            ?? throw new NotFoundException("MOD_VIOLATION_NOT_FOUND", "Không tìm thấy loại lỗi.");
        if (request.Name is { } name)
        {
            type.Name = name.Trim();
        }

        if (request.Severity is { } severity)
        {
            type.Severity = Enum.Parse<ViolationSeverity>(severity, ignoreCase: true);
        }

        if (request.DefaultAction is { } action)
        {
            type.DefaultAction = SanctionManager.ParseType(action);
        }

        await SaveTypeAsync(ct);
        return ToDto(type);
    }

    private async Task SaveTypeAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ix_violation_types_name")
        {
            throw new ConflictException("MOD_VIOLATION_NAME_TAKEN", "Đã có loại lỗi cùng tên.");
        }
    }

    private static ViolationTypeDto ToDto(ViolationType v) => new(
        v.Id, v.Name, Naming.ToSnakeCase(v.Severity.ToString()), Naming.ToSnakeCase(v.DefaultAction.ToString()));
}

/// <summary>
/// BR-MOD-06: số lần vi phạm hiển thị cho Staff, Admin: các lần bị xử phạt trong moderation.violation_window_months tháng gần
/// nhất, bỏ các lần gỡ vì xử sai (kể cả kháng nghị được chấp nhận); gỡ sớm vẫn tính (BR-MOD-07).
/// </summary>
public sealed class ViolationCounter(IModerationRepository moderation, ISystemSettings settings, TimeProvider clock)
{
    public async Task<int> CountAsync(Guid userId, CancellationToken ct)
    {
        var months = await settings.GetRequiredAsync<int>(SettingKeys.ViolationWindowMonths, ct);
        return await moderation.CountViolationsAsync(userId, clock.GetUtcNow().UtcDateTime.AddMonths(-months), ct);
    }
}
