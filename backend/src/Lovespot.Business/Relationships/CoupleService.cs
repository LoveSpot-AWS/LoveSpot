using FluentValidation;
using Lovespot.Business.Notifications;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Relationships;

/// <param name="Outgoing">true: lời mời tôi gửi; false: lời mời tôi nhận.</param>
public sealed record CoupleInvitationDto(Guid Id, UserLiteDto User, bool Outgoing, DateTime CreatedAt);

public sealed record CoupleInvitationsDto(
    IReadOnlyList<CoupleInvitationDto> Incoming, IReadOnlyList<CoupleInvitationDto> Outgoing);

/// <param name="MyPublic">Phần công khai của tôi.</param>
/// <param name="PartnerPublic">Phần công khai của người kia.</param>
/// <param name="IsPublic">Couple hiện trên hồ sơ: cả hai cùng bật (BR-MAT-05).</param>
/// <param name="PartnerDeactivated">
/// Người kia đang tự khóa (hoặc đã rút đồng ý chính sách, ẩn như tự khóa theo BR-ACC-17): web hiện "Tạm khóa" (BR-ACC-07).
/// Bị khóa có thời hạn hoặc vĩnh viễn thì không lộ ở đây, trả false.
/// </param>
public sealed record CoupleDto(
    Guid Id, UserLiteDto Partner, DateTime StartedAt, bool MyPublic, bool PartnerPublic, bool IsPublic, bool PartnerDeactivated);

public sealed record SetCouplePublicRequest(bool IsPublic);

public interface ICoupleService
{
    Task<CoupleInvitationsDto> ListInvitationsAsync(CancellationToken ct);
    Task<CoupleInvitationDto> InviteAsync(UserTargetRequest request, CancellationToken ct);
    Task CancelInvitationAsync(Guid id, CancellationToken ct);
    Task DeclineInvitationAsync(Guid id, CancellationToken ct);
    Task<CoupleDto> AcceptInvitationAsync(Guid id, CancellationToken ct);
    Task<CoupleDto> GetMineAsync(CancellationToken ct);
    Task<CoupleDto> SetPublicAsync(SetCouplePublicRequest request, CancellationToken ct);
    Task EndAsync(CancellationToken ct);
}

/// <summary>UC-MAT Couple: mời, rút, từ chối, chấp nhận, công khai, kết thúc.</summary>
public sealed class CoupleService(
    RelationshipGuard guard,
    IRelationshipRepository relationships,
    IUserRepository users,
    INotifier notifier,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<UserTargetRequest> targetValidator) : ICoupleService
{
    /// <summary>Lời mời đang chờ; người kia đã tự khóa hoặc bị khóa thì ẩn (BR-ACC-07).</summary>
    public async Task<CoupleInvitationsDto> ListInvitationsAsync(CancellationToken ct)
    {
        var me = guard.RequireMember();
        var invites = await relationships.GetCouplesOfUsersAsync([me], CoupleStatus.Pending, ct);
        var others = (await users.GetManyAsync(invites.Select(c => CoupleRules.Partner(c, me)).ToList(), ct))
            .Where(u => u.Status == UserStatus.Active)
            .ToDictionary(u => u.Id);

        var dtos = invites
            .Where(c => others.ContainsKey(CoupleRules.Partner(c, me)))
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => ToInvitationDto(c, me, others[CoupleRules.Partner(c, me)]))
            .ToList();
        return new CoupleInvitationsDto(dtos.Where(d => !d.Outgoing).ToList(), dtos.Where(d => d.Outgoing).ToList());
    }

    /// <summary>
    /// BR-MAT-04: chỉ mời người đang match, hoặc người từng là Couple với mình (BR-MAT-17).
    /// BR-MAT-12: một trong hai đã có Couple active thì không gửi được. BR-MAT-13: mỗi cặp một lời mời đang chờ.
    /// Lấy cùng khóa theo từng người như AcceptInvitationAsync (thứ tự id tăng dần) rồi mới kiểm tra: lời mời mới gửi đúng lúc
    /// một lời mời khác của một trong hai người đang được chấp nhận thì chạy sau, thấy Couple active và bị từ chối.
    /// </summary>
    public async Task<CoupleInvitationDto> InviteAsync(UserTargetRequest request, CancellationToken ct)
    {
        await targetValidator.ValidateAndThrowAsync(request, ct);
        var me = guard.RequireMember();
        if (request.UserId == me)
        {
            throw new AppException("MAT_CANNOT_INVITE_SELF", "Không mời được chính mình.");
        }

        var target = await guard.GetVisibleMemberAsync(me, request.UserId, ct);
        var keys = new[] { me, target.Id }.Order().Select(UserLockKey).ToList();
        Couple couple = null!;

        try
        {
            await locks.RunAsync(keys[0], async c =>
            {
                await locks.LockAsync(keys[1], c);

                var match = await relationships.GetMatchForPairForUpdateAsync(me, target.Id, c);
                if (match?.Status != MatchStatus.Active
                    && !await relationships.AnyCoupleBetweenAsync(me, target.Id, CoupleStatus.Ended, c))
                {
                    throw new ConflictException(
                        "MAT_COUPLE_NOT_ELIGIBLE", "Chỉ mời được người đang match hoặc người từng là Couple với bạn.");
                }

                if (await relationships.AnyCoupleOfUsersAsync([me, target.Id], CoupleStatus.Active, c))
                {
                    throw AlreadyInCouple();
                }

                if ((await relationships.GetCouplesBetweenForUpdateAsync(me, target.Id, [CoupleStatus.Pending], c)).Count > 0)
                {
                    throw InvitePending();
                }

                couple = new Couple
                {
                    User1Id = me,
                    User2Id = target.Id,
                    RequestedBy = me,
                    Status = CoupleStatus.Pending,
                    CreatedAt = clock.GetUtcNow().UtcDateTime,
                };
                relationships.AddCouple(couple);
                await notifier.NotifyAsync(
                    target.Id, me, NotificationType.CoupleInvite, NotificationTargetType.Couple, couple.Id, c);
            }, ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ux_couples_pending_pair")
        {
            throw InvitePending();
        }

        return ToInvitationDto(couple, me, target);
    }

    /// <summary>BR-MAT-13: người gửi rút lại lời mời đang chờ.</summary>
    public async Task CancelInvitationAsync(Guid id, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var invite = await GetPendingInviteAsync(id, me, asSender: true, ct);
        invite.Status = CoupleStatus.Cancelled;
        invite.EndedBy = me;
        invite.EndedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>BR-MAT-13: người nhận từ chối; người gửi không nhận thông báo và mời lại được ngay.</summary>
    public async Task DeclineInvitationAsync(Guid id, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var invite = await GetPendingInviteAsync(id, me, asSender: false, ct);
        invite.Status = CoupleStatus.Declined;
        invite.EndedBy = me;
        invite.EndedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// BR-MAT-04: Couple hình thành khi người nhận chấp nhận. BR-MAT-12: mọi lời mời đang chờ khác của hai người
    /// tự hết hiệu lực (superseded); trigger couples_one_active_per_user chặn hai lời mời được chấp nhận cùng lúc.
    /// BR-MAT-17: Couple cũ mời lại thì match cũ trở lại active.
    /// Khóa theo từng người của cặp (lấy theo thứ tự id tăng dần để không deadlock) rồi mới đọc lại lời mời: hai lần chấp nhận
    /// cùng lúc có chung một người chạy lần lượt, lần sau thấy lời mời đã hết hiệu lực hoặc đã có Couple.
    /// </summary>
    public async Task<CoupleDto> AcceptInvitationAsync(Guid id, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var snapshot = await relationships.GetCoupleAsync(id, ct);
        if (snapshot is null || !CoupleRules.Involves(snapshot, me) || snapshot.RequestedBy == me)
        {
            throw InviteNotFound();
        }

        var keys = new[] { me, snapshot.RequestedBy }.Order().Select(UserLockKey).ToList();
        Couple invite = null!;
        User requester = null!;
        try
        {
            await locks.RunAsync(keys[0], async c =>
            {
                await locks.LockAsync(keys[1], c);
                invite = await GetPendingInviteAsync(id, me, asSender: false, c);
                requester = await guard.GetVisibleMemberAsync(me, invite.RequestedBy, c);

                if (await relationships.AnyCoupleOfUsersAsync([me, requester.Id], CoupleStatus.Active, c))
                {
                    throw AlreadyInCouple();
                }

                var now = clock.GetUtcNow().UtcDateTime;
                invite.Status = CoupleStatus.Active;
                invite.StartedAt = now;

                var otherInvites = await relationships.GetCouplesOfUsersForUpdateAsync(
                    [me, requester.Id], CoupleStatus.Pending, c);
                foreach (var other in otherInvites.Where(x => x.Id != invite.Id))
                {
                    CoupleRules.CancelInvite(other, CoupleEndReason.Superseded, endedBy: null, now);
                }

                var match = await relationships.GetMatchForPairForUpdateAsync(me, requester.Id, c);
                if (match is { Status: MatchStatus.Unmatched })
                {
                    match.Status = MatchStatus.Active;
                    match.UnmatchedAt = null;
                }
            }, ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "uq_couples_one_active_per_user")
        {
            throw AlreadyInCouple();
        }

        return ToCoupleDto(invite, me, requester);
    }

    /// <summary>Khóa advisory theo một người dùng cho các thao tác tạo Couple (BR-MAT-12).</summary>
    public static long UserLockKey(Guid userId) => PairLock.Key("couple-user", userId, userId);

    public async Task<CoupleDto> GetMineAsync(CancellationToken ct)
    {
        var me = guard.RequireMember();
        var couple = await GetActiveCoupleAsync(me, ct);
        return await ToCoupleDtoAsync(couple, me, ct);
    }

    /// <summary>BR-MAT-05: chỉ đổi phần công khai của người gọi; Couple hiện trên hồ sơ khi cả hai cùng bật.</summary>
    public async Task<CoupleDto> SetPublicAsync(SetCouplePublicRequest request, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var couple = await GetActiveCoupleAsync(me, ct);
        CoupleRules.SetMyPublic(couple, me, request.IsPublic);
        await unitOfWork.SaveChangesAsync(ct);
        return await ToCoupleDtoAsync(couple, me, ct);
    }

    /// <summary>
    /// BR-MAT-14: một bên tự kết thúc, người còn lại nhận thông báo; Couple gỡ khỏi hồ sơ cả hai.
    /// BR-MAT-15: match giữa hai người tự hủy.
    /// </summary>
    public async Task EndAsync(CancellationToken ct)
    {
        var me = guard.RequireMember();
        var couple = await GetActiveCoupleAsync(me, ct);
        var partner = CoupleRules.Partner(couple, me);
        var now = clock.GetUtcNow().UtcDateTime;

        CoupleRules.End(couple, CoupleEndReason.UserEnded, me, now);
        var match = await relationships.GetMatchForPairForUpdateAsync(me, partner, ct);
        if (match is { Status: MatchStatus.Active })
        {
            match.Status = MatchStatus.Unmatched;
            match.UnmatchedAt = now;
        }

        await notifier.NotifyAsync(partner, me, NotificationType.CoupleEnded, NotificationTargetType.Couple, couple.Id, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<Couple> GetPendingInviteAsync(Guid id, Guid me, bool asSender, CancellationToken ct)
    {
        var invite = await relationships.GetCoupleForUpdateAsync(id, ct);
        if (invite is null
            || !CoupleRules.Involves(invite, me)
            || (invite.RequestedBy == me) != asSender
            || invite.Status is CoupleStatus.Active or CoupleStatus.Ended)
        {
            throw InviteNotFound();
        }

        if (invite.Status != CoupleStatus.Pending)
        {
            throw new ConflictException("MAT_COUPLE_INVITE_NOT_PENDING", "Lời mời không còn chờ phản hồi.");
        }

        return invite;
    }

    private async Task<Couple> GetActiveCoupleAsync(Guid me, CancellationToken ct) =>
        await relationships.GetCoupleOfUserForUpdateAsync(me, CoupleStatus.Active, ct)
        ?? throw new NotFoundException("MAT_COUPLE_NOT_FOUND", "Bạn chưa có Couple.");

    /// <summary>Người kia đã tự khóa thì Couple vẫn giữ (BR-MAT-16), nên vẫn hiện người kia ở đây.</summary>
    private async Task<CoupleDto> ToCoupleDtoAsync(Couple couple, Guid me, CancellationToken ct)
    {
        var partner = await users.GetAsync(CoupleRules.Partner(couple, me), ct)
            ?? throw new NotFoundException("MAT_COUPLE_NOT_FOUND", "Bạn chưa có Couple.");
        return ToCoupleDto(couple, me, partner);
    }

    private static CoupleDto ToCoupleDto(Couple c, Guid me, User partner) => new(
        c.Id,
        ProfileCardBuilder.ToLite(partner),
        c.StartedAt ?? c.CreatedAt,
        CoupleRules.MyPublic(c, me),
        CoupleRules.MyPublic(c, partner.Id),
        CoupleRules.IsPublic(c),
        PartnerDeactivated: partner.Status == UserStatus.Deactivated); // BR-ACC-07: chỉ lộ tự khóa, không lộ suspended, banned.

    private static CoupleInvitationDto ToInvitationDto(Couple c, Guid me, User other) =>
        new(c.Id, ProfileCardBuilder.ToLite(other), c.RequestedBy == me, c.CreatedAt);

    private static NotFoundException InviteNotFound() =>
        new("MAT_COUPLE_INVITE_NOT_FOUND", "Không tìm thấy lời mời Couple.");

    private static ConflictException AlreadyInCouple() =>
        new("MAT_ALREADY_IN_COUPLE", "Bạn hoặc người này đang có Couple.");

    private static ConflictException InvitePending() =>
        new("MAT_COUPLE_INVITE_PENDING", "Hai người đã có lời mời Couple đang chờ.");
}
