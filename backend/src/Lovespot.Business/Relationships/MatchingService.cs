using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Relationships;

/// <param name="Action">"like" hoặc "skip".</param>
public sealed record SwipeRequest(Guid ToUserId, string Action);

/// <param name="MatchId">Có khi lượt thích này tạo match (BR-MAT-03).</param>
public sealed record SwipeResultDto(bool Matched, Guid? MatchId);

public sealed record MatchDto(Guid Id, UserLiteDto User, DateTime CreatedAt);

public sealed class SwipeRequestValidator : AbstractValidator<SwipeRequest>
{
    public SwipeRequestValidator()
    {
        RuleFor(x => x.ToUserId).NotEmpty();
        RuleFor(x => x.Action).Must(a => a is "like" or "skip").WithMessage("Action là like hoặc skip.");
    }
}

public interface IMatchingService
{
    Task<IReadOnlyList<UserCardDto>> GetSuggestionsAsync(CancellationToken ct);
    Task<SwipeResultDto> SwipeAsync(SwipeRequest request, CancellationToken ct);
    Task<PageResult<MatchDto>> ListMatchesAsync(PageQuery page, CancellationToken ct);
    Task UnmatchAsync(Guid matchId, CancellationToken ct);
}

/// <summary>UC-MAT-01 Ghép đôi, UC-MAT-02 Xem match, hủy match.</summary>
public sealed class MatchingService(
    RelationshipGuard guard,
    ProfileCardBuilder cards,
    IRelationshipRepository relationships,
    IUserRepository users,
    INotifier notifier,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<SwipeRequest> swipeValidator,
    IValidator<PageQuery> pageValidator) : IMatchingService
{
    /// <summary>Mỗi lần trả 20 hồ sơ (cỡ lô do dự án chọn, BR không quy định).</summary>
    public const int SuggestionBatchSize = 20;

    /// <summary>
    /// BR-MAT-01: khớp giới tính hai chiều. BR-MAT-02: chưa quẹt. BR-MAT-06: người đang có Couple vẫn hiện.
    /// BR-MAT-11: không chặn nhau. BR-MAT-26: chỉ Member đang active; xếp theo số sở thích chung giảm dần,
    /// rồi tài khoản mới hơn trước.
    /// </summary>
    public async Task<IReadOnlyList<UserCardDto>> GetSuggestionsAsync(CancellationToken ct)
    {
        var me = guard.RequireMember();
        var user = await users.GetAsync(me, ct);
        if (user?.GenderId is not { } genderId)
        {
            return [];
        }

        var people = await relationships.GetSuggestionsAsync(
            me, genderId, UserRole.Member, UserStatus.Active, SuggestionBatchSize, ct);
        return await cards.BuildAsync(me, people, ct);
    }

    /// <summary>
    /// BR-MAT-02: mỗi người quẹt một người một lần. BR-MAT-03: hai người cùng thích thì tạo match, cả hai nhận thông báo.
    /// Khóa theo cặp để hai người thích nhau cùng lúc chạy lần lượt: người sau chắc chắn thấy lượt thích của người trước.
    /// </summary>
    public async Task<SwipeResultDto> SwipeAsync(SwipeRequest request, CancellationToken ct)
    {
        await swipeValidator.ValidateAndThrowAsync(request, ct);
        var me = guard.RequireMember();
        if (request.ToUserId == me)
        {
            throw new AppException("MAT_CANNOT_SWIPE_SELF", "Không quẹt được chính mình.");
        }

        var target = await guard.GetVisibleMemberAsync(me, request.ToUserId, ct);
        await EnsureCompatibleAsync(me, target, ct);

        var like = request.Action == "like";
        var now = clock.GetUtcNow().UtcDateTime;
        Guid? matchId = null;

        try
        {
            await locks.RunAsync(PairLock.Key("match", me, target.Id), async c =>
            {
                if (await relationships.SwipeExistsAsync(me, target.Id, c))
                {
                    throw AlreadySwiped();
                }

                relationships.AddSwipe(new Swipe
                {
                    FromUserId = me,
                    ToUserId = target.Id,
                    Action = like ? SwipeAction.Like : SwipeAction.Skip,
                    CreatedAt = now,
                });

                if (like
                    && await relationships.HasLikedAsync(target.Id, me, c)
                    && await relationships.GetMatchForPairForUpdateAsync(me, target.Id, c) is null)
                {
                    // ck_matches_user_order: user1_id < user2_id. Guid.CompareTo so sánh cùng thứ tự với uuid của PostgreSQL.
                    var (user1, user2) = me.CompareTo(target.Id) < 0 ? (me, target.Id) : (target.Id, me);
                    var match = new Match { User1Id = user1, User2Id = user2, Status = MatchStatus.Active, CreatedAt = now };
                    relationships.AddMatch(match);
                    matchId = match.Id;

                    await notifier.NotifyAsync(target.Id, me, NotificationType.Match, NotificationTargetType.Match, match.Id, c);
                    await notifier.NotifyAsync(me, target.Id, NotificationType.Match, NotificationTargetType.Match, match.Id, c);
                }
            }, ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ix_swipes_from_user_id_to_user_id")
        {
            throw AlreadySwiped();
        }

        return new SwipeResultDto(matchId is not null, matchId);
    }

    /// <summary>Match đang active; người kia đã tự khóa hoặc bị khóa thì ẩn (BR-ACC-07).</summary>
    public async Task<PageResult<MatchDto>> ListMatchesAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var me = guard.RequireMember();
        var rows = await relationships.ListMatchesAsync(
            me, MatchStatus.Active, UserStatus.Active, page.Skip, page.Take, ct);
        return page.ToResult(rows, r => new MatchDto(r.Item.Id, ProfileCardBuilder.ToLite(r.User), r.Item.CreatedAt));
    }

    /// <summary>
    /// BR-MAT-18: một bên tự hủy, người kia không nhận thông báo. BR-MAT-19: lời mời Couple đang chờ giữa hai người
    /// tự hủy; đang là Couple thì Couple kết thúc và người kia nhận thông báo như BR-MAT-14; kết nối, follow giữ nguyên.
    /// BR-MAT-20: không match lại được (lượt quẹt vẫn còn).
    /// </summary>
    public async Task UnmatchAsync(Guid matchId, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var match = await relationships.GetMatchForUpdateAsync(matchId, ct);
        if (match is null || (match.User1Id != me && match.User2Id != me) || match.Status != MatchStatus.Active)
        {
            throw new NotFoundException("MAT_MATCH_NOT_FOUND", "Không tìm thấy match.");
        }

        var other = match.User1Id == me ? match.User2Id : match.User1Id;
        var now = clock.GetUtcNow().UtcDateTime;
        match.Status = MatchStatus.Unmatched;
        match.UnmatchedAt = now;

        var couples = await relationships.GetCouplesBetweenForUpdateAsync(
            me, other, [CoupleStatus.Pending, CoupleStatus.Active], ct);
        foreach (var couple in couples)
        {
            if (couple.Status == CoupleStatus.Pending)
            {
                CoupleRules.CancelInvite(couple, CoupleEndReason.Unmatched, me, now);
            }
            else
            {
                CoupleRules.End(couple, CoupleEndReason.Unmatched, me, now);
                await notifier.NotifyAsync(
                    other, me, NotificationType.CoupleEnded, NotificationTargetType.Couple, couple.Id, ct);
            }
        }

        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>BR-MAT-01: chỉ quẹt được người khớp giới tính hai chiều, như danh sách gợi ý.</summary>
    private async Task EnsureCompatibleAsync(Guid me, User target, CancellationToken ct)
    {
        var meUser = await users.GetAsync(me, ct);
        var mySeeking = await users.GetSeekingGenderIdsAsync(me, ct);
        var theirSeeking = await users.GetSeekingGenderIdsAsync(target.Id, ct);
        if (meUser?.GenderId is not { } myGender
            || target.GenderId is not { } theirGender
            || !mySeeking.Contains(theirGender)
            || !theirSeeking.Contains(myGender))
        {
            throw new AppException("MAT_NOT_COMPATIBLE", "Người này không nằm trong tiêu chí ghép đôi của bạn.");
        }
    }

    private static ConflictException AlreadySwiped() =>
        new("MAT_ALREADY_SWIPED", "Bạn đã quẹt người này rồi.");
}
