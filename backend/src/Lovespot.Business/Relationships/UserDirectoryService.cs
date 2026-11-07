using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Relationships;

/// <param name="Q">Một phần họ tên, 1 đến 100 ký tự.</param>
public sealed record SearchUsersQuery(string? Q, int Page = 1, int PageSize = 20);

/// <summary>Quan hệ giữa người xem và chủ hồ sơ.</summary>
/// <param name="Connection">"none", "outgoing_pending", "incoming_pending" hoặc "connected".</param>
/// <param name="CoupleInvite">"none", "sent" hoặc "received" (lời mời Couple đang chờ).</param>
public sealed record RelationshipDto(
    Guid? MatchId,
    string Connection,
    Guid? ConnectionId,
    bool Following,
    bool FollowsMe,
    string CoupleInvite,
    Guid? CoupleInviteId,
    bool IsMyCouple);

/// <param name="Relationship">Null khi xem hồ sơ của chính mình.</param>
public sealed record UserProfileDto(UserCardDto Profile, RelationshipDto? Relationship);

public sealed class SearchUsersQueryValidator : AbstractValidator<SearchUsersQuery>
{
    public SearchUsersQueryValidator()
    {
        RuleFor(x => x.Q).Must(q => q is not null && q.Trim().Length is >= 1 and <= 100)
            .WithMessage("Từ khóa từ 1 đến 100 ký tự.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public interface IUserDirectoryService
{
    Task<PageResult<UserCardDto>> SearchAsync(SearchUsersQuery query, CancellationToken ct);
    Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken ct);
}

/// <summary>UC-MAT-12 Tìm kiếm người dùng, xem hồ sơ qua link hoặc mã QR (BR-MAT-25, BR-MAT-27).</summary>
public sealed class UserDirectoryService(
    RelationshipGuard guard,
    ProfileCardBuilder cards,
    IRelationshipRepository relationships,
    IUserRepository users,
    IValidator<SearchUsersQuery> searchValidator) : IUserDirectoryService
{
    private static readonly ConnectionStatus[] OpenConnections = [ConnectionStatus.Pending, ConnectionStatus.Accepted];

    /// <summary>BR-MAT-25: tìm theo tên; người chặn nhau không thấy nhau. Chỉ Member đang active.</summary>
    public async Task<PageResult<UserCardDto>> SearchAsync(SearchUsersQuery query, CancellationToken ct)
    {
        await searchValidator.ValidateAndThrowAsync(query, ct);
        var me = guard.RequireMember();
        var page = new PageQuery(query.Page, query.PageSize);
        var pattern = "%" + EscapeLike(query.Q!.Trim()) + "%";

        var rows = await relationships.SearchUsersAsync(
            me, pattern, UserRole.Member, UserStatus.Active, page.Skip, page.Take, ct);
        var built = await cards.BuildAsync(me, rows.Take(page.PageSize).ToList(), ct);
        return new PageResult<UserCardDto>(built, page.Page, page.PageSize, rows.Count > page.PageSize);
    }

    /// <summary>BR-MAT-27: hồ sơ công khai và quan hệ với người xem. BR-MAT-11: chặn nhau thì không thấy.</summary>
    public async Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken ct)
    {
        var me = guard.RequireMember();
        if (userId == me)
        {
            var self = await users.GetAsync(me, ct) ?? throw RelationshipGuard.UserNotFound();
            return new UserProfileDto((await cards.BuildAsync(me, [self], ct))[0], null);
        }

        var target = await guard.GetVisibleMemberAsync(me, userId, ct);
        var card = (await cards.BuildAsync(me, [target], ct))[0];

        var match = await relationships.GetMatchForPairForUpdateAsync(me, target.Id, ct);
        var connection = (await relationships.GetConnectionsBetweenForUpdateAsync(me, target.Id, OpenConnections, ct))
            .FirstOrDefault();
        var couples = await relationships.GetCouplesBetweenForUpdateAsync(
            me, target.Id, [CoupleStatus.Pending, CoupleStatus.Active], ct);
        var invite = couples.FirstOrDefault(c => c.Status == CoupleStatus.Pending);

        var relationship = new RelationshipDto(
            match is { Status: MatchStatus.Active } ? match.Id : null,
            connection switch
            {
                null => "none",
                { Status: ConnectionStatus.Accepted } => "connected",
                _ when connection.RequesterId == me => "outgoing_pending",
                _ => "incoming_pending",
            },
            connection?.Id,
            await relationships.GetUserFollowForUpdateAsync(me, target.Id, ct) is not null,
            await relationships.GetUserFollowForUpdateAsync(target.Id, me, ct) is not null,
            invite is null ? "none" : invite.RequestedBy == me ? "sent" : "received",
            invite?.Id,
            couples.Any(c => c.Status == CoupleStatus.Active));

        return new UserProfileDto(card, relationship);
    }

    /// <summary>Thoát ký tự đặc biệt của LIKE; repository dùng "\" làm ký tự thoát.</summary>
    public static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
