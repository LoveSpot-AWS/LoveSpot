using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Relationships;

/// <param name="Status">"pending", "accepted".</param>
/// <param name="Outgoing">true: tôi là người gửi lời mời.</param>
public sealed record ConnectionDto(
    Guid Id, string Status, bool Outgoing, UserLiteDto User, DateTime CreatedAt, DateTime? RespondedAt);

/// <param name="Type">"accepted" (mặc định), "incoming" hoặc "outgoing" (lời mời đang chờ).</param>
public sealed record ListConnectionsQuery(string? Type = null, int Page = 1, int PageSize = 20);

public sealed class ListConnectionsQueryValidator : AbstractValidator<ListConnectionsQuery>
{
    public ListConnectionsQueryValidator()
    {
        RuleFor(x => x.Type).Must(t => t is null or "accepted" or "incoming" or "outgoing")
            .WithMessage("Type là accepted, incoming hoặc outgoing.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public interface IConnectionService
{
    Task<ConnectionDto> SendAsync(UserTargetRequest request, CancellationToken ct);
    Task<PageResult<ConnectionDto>> ListAsync(ListConnectionsQuery query, CancellationToken ct);
    Task CancelAsync(Guid id, CancellationToken ct);
    Task DeclineAsync(Guid id, CancellationToken ct);
    Task<ConnectionDto> AcceptAsync(Guid id, CancellationToken ct);
    Task RemoveAsync(Guid id, CancellationToken ct);
}

/// <summary>UC-MAT Kết nối: quan hệ hai chiều, có lời mời (BR-MAT-07).</summary>
public sealed class ConnectionService(
    RelationshipGuard guard,
    IRelationshipRepository relationships,
    INotifier notifier,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<UserTargetRequest> targetValidator,
    IValidator<ListConnectionsQuery> listValidator) : IConnectionService
{
    private static readonly ConnectionStatus[] OpenStatuses = [ConnectionStatus.Pending, ConnectionStatus.Accepted];

    /// <summary>
    /// BR-MAT-07: gửi lời mời, người nhận nhận thông báo. Mỗi cặp tối đa một dòng pending hoặc accepted
    /// (ux_connections_open_pair). Người kia đã gửi lời mời cho mình thì trả MAT_CONNECTION_PENDING
    /// kèm id lời mời để chấp nhận, không tự chấp nhận.
    /// </summary>
    public async Task<ConnectionDto> SendAsync(UserTargetRequest request, CancellationToken ct)
    {
        await targetValidator.ValidateAndThrowAsync(request, ct);
        var me = guard.RequireMember();
        if (request.UserId == me)
        {
            throw new AppException("MAT_CANNOT_CONNECT_SELF", "Không kết nối được với chính mình.");
        }

        var target = await guard.GetVisibleMemberAsync(me, request.UserId, ct);
        var open = (await relationships.GetConnectionsBetweenForUpdateAsync(me, target.Id, OpenStatuses, ct))
            .FirstOrDefault();
        if (open is not null)
        {
            throw open.Status == ConnectionStatus.Accepted
                ? new ConflictException("MAT_ALREADY_CONNECTED", "Hai người đã kết nối.")
                : open.RequesterId == me
                    ? AlreadySent()
                    : new ConflictException(
                        "MAT_CONNECTION_PENDING",
                        "Người này đã gửi lời mời kết nối cho bạn; hãy chấp nhận lời mời đó.",
                        new Dictionary<string, object?> { ["connectionId"] = open.Id });
        }

        var connection = new Connection
        {
            RequesterId = me,
            AddresseeId = target.Id,
            Status = ConnectionStatus.Pending,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        relationships.AddConnection(connection);
        await notifier.NotifyAsync(
            target.Id, me, NotificationType.ConnectionRequest, NotificationTargetType.Connection, connection.Id, ct);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ux_connections_open_pair")
        {
            throw AlreadySent();
        }

        return ToDto(connection, me, target);
    }

    /// <summary>Người kia đã tự khóa hoặc bị khóa thì ẩn (BR-ACC-07).</summary>
    public async Task<PageResult<ConnectionDto>> ListAsync(ListConnectionsQuery query, CancellationToken ct)
    {
        await listValidator.ValidateAndThrowAsync(query, ct);
        var me = guard.RequireMember();
        var (status, outgoing) = query.Type switch
        {
            "incoming" => (ConnectionStatus.Pending, (bool?)false),
            "outgoing" => (ConnectionStatus.Pending, true),
            _ => (ConnectionStatus.Accepted, null),
        };
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await relationships.ListConnectionsAsync(
            me, status, outgoing, UserStatus.Active, page.Skip, page.Take, ct);
        return page.ToResult(rows, r => ToDto(r.Item, me, r.User));
    }

    /// <summary>BR-MAT-22: người gửi rút lại lời mời đang chờ; không thông báo.</summary>
    public async Task CancelAsync(Guid id, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var connection = await GetAsync(id, me, c => c.RequesterId == me, ct);
        EnsurePending(connection);
        connection.Status = ConnectionStatus.Cancelled;
        connection.EndedAt = clock.GetUtcNow().UtcDateTime;
        connection.EndedBy = me;
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>BR-MAT-22: người nhận từ chối; người gửi không nhận thông báo và gửi lại được ngay.</summary>
    public async Task DeclineAsync(Guid id, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var connection = await GetAsync(id, me, c => c.AddresseeId == me, ct);
        EnsurePending(connection);
        connection.Status = ConnectionStatus.Declined;
        connection.RespondedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>BR-MAT-07: người nhận chấp nhận, người gửi nhận thông báo. BR-MAT-09: hai người tự động follow nhau.
    /// Chạy dưới khóa follow của cặp (cùng khóa với PUT /api/follows): lời mời được đọc lại trong khóa, nên hai lần
    /// chấp nhận cùng lúc chỉ một lần thành công và chỉ một thông báo; follow đã có thì không chèn lại.
    /// </summary>
    public async Task<ConnectionDto> AcceptAsync(Guid id, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var snapshot = await relationships.GetConnectionAsync(id, ct);
        if (snapshot is null || snapshot.AddresseeId != me)
        {
            throw ConnectionNotFound();
        }

        var requester = await guard.GetVisibleMemberAsync(me, snapshot.RequesterId, ct);
        Connection connection = null!;
        await locks.RunAsync(FollowService.FollowLockKey(me, requester.Id), async c =>
        {
            connection = await relationships.GetConnectionForUpdateAsync(id, c) ?? throw ConnectionNotFound();
            EnsurePending(connection);

            var now = clock.GetUtcNow().UtcDateTime;
            connection.Status = ConnectionStatus.Accepted;
            connection.RespondedAt = now;

            await FollowIfMissingAsync(me, requester.Id, now, c);
            await FollowIfMissingAsync(requester.Id, me, now, c);
            await notifier.NotifyAsync(
                requester.Id, me, NotificationType.ConnectionAccepted, NotificationTargetType.Connection, connection.Id, c);
        }, ct);

        return ToDto(connection, me, requester);
    }

    /// <summary>BR-MAT-21: một bên tự hủy, người kia không nhận thông báo; follow hai chiều giữ nguyên.</summary>
    public async Task RemoveAsync(Guid id, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var connection = await GetAsync(id, me, _ => true, ct);
        if (connection.Status != ConnectionStatus.Accepted)
        {
            throw new ConflictException("MAT_NOT_CONNECTED", "Hai người chưa kết nối.");
        }

        connection.Status = ConnectionStatus.Removed;
        connection.EndedAt = clock.GetUtcNow().UtcDateTime;
        connection.EndedBy = me;
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task FollowIfMissingAsync(Guid followerId, Guid followingUserId, DateTime now, CancellationToken ct)
    {
        if (await relationships.GetUserFollowForUpdateAsync(followerId, followingUserId, ct) is null)
        {
            relationships.AddFollow(new Follow { FollowerId = followerId, FollowingUserId = followingUserId, CreatedAt = now });
        }
    }

    /// <summary>Lời mời, kết nối mà người gọi là một bên và đúng vai (người gửi hoặc người nhận).</summary>
    private async Task<Connection> GetAsync(Guid id, Guid me, Func<Connection, bool> role, CancellationToken ct)
    {
        var connection = await relationships.GetConnectionForUpdateAsync(id, ct);
        if (connection is null || (connection.RequesterId != me && connection.AddresseeId != me) || !role(connection))
        {
            throw ConnectionNotFound();
        }

        return connection;
    }

    private static void EnsurePending(Connection connection)
    {
        if (connection.Status != ConnectionStatus.Pending)
        {
            throw new ConflictException("MAT_CONNECTION_NOT_PENDING", "Lời mời không còn chờ phản hồi.");
        }
    }

    private static ConnectionDto ToDto(Connection c, Guid me, User other) => new(
        c.Id, Naming.ToSnakeCase(c.Status.ToString()), c.RequesterId == me, ProfileCardBuilder.ToLite(other),
        c.CreatedAt, c.RespondedAt);

    private static NotFoundException ConnectionNotFound() =>
        new("MAT_CONNECTION_NOT_FOUND", "Không tìm thấy lời mời hoặc kết nối.");

    private static ConflictException AlreadySent() =>
        new("MAT_CONNECTION_ALREADY_SENT", "Bạn đã gửi lời mời kết nối cho người này.");
}
