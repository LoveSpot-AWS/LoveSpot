using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;
using Microsoft.Extensions.Logging;

namespace Lovespot.Business.Notifications;

// ---------- DTO ----------

public sealed record NotificationActorDto(Guid Id, string FullName, string? AvatarUrl);

/// <param name="Type">Loại thông báo dạng snake_case, ví dụ "match", "couple_invite", "booking_update".</param>
/// <param name="TargetType">Loại đối tượng, ví dụ "user", "couple", "booking"; mở đối tượng bằng TargetId.</param>
/// <param name="Actor">Người gây ra; null khi thông báo đến từ hệ thống.</param>
public sealed record NotificationDto(
    Guid Id,
    string Type,
    string TargetType,
    Guid? TargetId,
    NotificationActorDto? Actor,
    DateTime? ReadAt,
    DateTime CreatedAt);

/// <param name="Cursor">NextCursor của trang trước; bỏ trống để lấy trang đầu.</param>
public sealed record ListNotificationsQuery(string? Cursor = null, int Limit = 20);

public sealed record UnreadCountDto(int Count);

public sealed record MarkAllReadResultDto(int Updated);

public sealed class ListNotificationsQueryValidator : AbstractValidator<ListNotificationsQuery>
{
    public ListNotificationsQueryValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, 50);
    }
}

// ---------- Ghi thông báo (dùng chung cho mọi module) ----------

/// <summary>
/// Các service gọi để tạo thông báo. Thông báo được thêm vào cùng transaction của use case: use case
/// lưu thành công thì thông báo mới được lưu, rồi được đẩy realtime (xem <see cref="INotificationDispatcher"/>).
/// </summary>
public interface INotifier
{
    /// <param name="actorId">Người gây ra; null khi là hệ thống.</param>
    Task NotifyAsync(
        Guid recipientId,
        Guid? actorId,
        NotificationType type,
        NotificationTargetType targetType,
        Guid? targetId,
        CancellationToken ct);
}

/// <summary>Đẩy một thông báo đã lưu tới người nhận đang mở web. Lớp API cài đặt bằng SignalR.</summary>
public interface INotificationPusher
{
    Task PushAsync(Guid recipientId, NotificationDto notification, CancellationToken ct);
}

/// <summary>
/// Lớp API gọi sau khi request xử lý thành công (dữ liệu đã commit) để đẩy các thông báo của request đó.
/// Request lỗi thì không gọi: transaction đã rollback nên thông báo cũng không được lưu.
/// </summary>
public interface INotificationDispatcher
{
    Task DispatchPendingAsync(CancellationToken ct);

    /// <summary>
    /// Bỏ các thông báo chờ đẩy của request. Dùng khi thao tác "gọi lại không lỗi" phát hiện dòng đã có
    /// (lỗi unique) và coi như thành công: transaction đã rollback nên thông báo không được lưu, cũng không được đẩy.
    /// </summary>
    void DiscardPending();
}

/// <summary>Một đối tượng mỗi request, giữ thông báo chờ đẩy.</summary>
public sealed class Notifier(
    INotificationRepository notifications,
    IRelationshipRepository relationships,
    IUserRepository users,
    INotificationPusher pusher,
    TimeProvider clock,
    ILogger<Notifier> logger) : INotifier, INotificationDispatcher
{
    private readonly List<(Guid RecipientId, NotificationDto Dto)> _pending = [];

    /// <summary>
    /// BR-MAT-11: người bị chặn không nhận thông báo. Người nhận và người gây ra đã chặn nhau (một trong hai chiều)
    /// thì bỏ qua. Không tự gửi thông báo cho chính mình.
    /// </summary>
    public async Task NotifyAsync(
        Guid recipientId,
        Guid? actorId,
        NotificationType type,
        NotificationTargetType targetType,
        Guid? targetId,
        CancellationToken ct)
    {
        User? actor = null;
        if (actorId is { } a)
        {
            if (a == recipientId || await relationships.IsBlockedEitherAsync(recipientId, a, ct))
            {
                return;
            }

            actor = await users.GetAsync(a, ct);
        }

        var notification = new Notification
        {
            RecipientId = recipientId,
            ActorId = actorId,
            Type = type,
            TargetType = targetType,
            TargetId = targetId,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        notifications.Add(notification);
        _pending.Add((recipientId, NotificationService.ToDto(notification, actor)));
    }

    public void DiscardPending() => _pending.Clear();

    public async Task DispatchPendingAsync(CancellationToken ct)
    {
        var batch = _pending.ToList();
        _pending.Clear();

        foreach (var (recipientId, dto) in batch)
        {
            try
            {
                await pusher.PushAsync(recipientId, dto, ct);
            }
            // Đẩy realtime lỗi thì thông báo vẫn đã lưu; người nhận thấy khi mở danh sách.
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không đẩy được thông báo {NotificationId}", dto.Id);
            }
        }
    }
}

// ---------- Đọc thông báo ----------

public interface INotificationService
{
    Task<CursorPage<NotificationDto>> ListAsync(ListNotificationsQuery query, CancellationToken ct);
    Task<UnreadCountDto> CountUnreadAsync(CancellationToken ct);
    Task MarkReadAsync(Guid id, CancellationToken ct);
    Task<MarkAllReadResultDto> MarkAllReadAsync(CancellationToken ct);
}

/// <summary>Danh sách thông báo của người đang đăng nhập; phân trang theo con trỏ (tài liệu kiến trúc, mục 4).</summary>
public sealed class NotificationService(
    INotificationRepository notifications,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<ListNotificationsQuery> listValidator) : INotificationService
{
    public async Task<CursorPage<NotificationDto>> ListAsync(ListNotificationsQuery query, CancellationToken ct)
    {
        await listValidator.ValidateAndThrowAsync(query, ct);
        DateTime? beforeCreatedAt = null;
        Guid? beforeId = null;
        if (query.Cursor is not null)
        {
            if (!Cursor.TryDecode(query.Cursor, out var createdAt, out var id))
            {
                throw new AppException("NTF_INVALID_CURSOR", "Con trỏ phân trang không hợp lệ.");
            }

            (beforeCreatedAt, beforeId) = (createdAt, id);
        }

        var rows = await notifications.ListAsync(UserId, beforeCreatedAt, beforeId, query.Limit + 1, ct);
        var items = rows.Take(query.Limit).Select(r => ToDto(r.Notification, r.Actor)).ToList();
        var next = rows.Count > query.Limit ? Cursor.Encode(items[^1].CreatedAt, items[^1].Id) : null;
        return new CursorPage<NotificationDto>(items, next);
    }

    public async Task<UnreadCountDto> CountUnreadAsync(CancellationToken ct) =>
        new(await notifications.CountUnreadAsync(UserId, ct));

    /// <summary>Đã đọc rồi thì giữ nguyên thời điểm đọc lần đầu.</summary>
    public async Task MarkReadAsync(Guid id, CancellationToken ct)
    {
        var notification = await notifications.GetForUpdateAsync(id, UserId, ct)
            ?? throw new NotFoundException("NTF_NOT_FOUND", "Không tìm thấy thông báo.");
        if (notification.ReadAt is null)
        {
            notification.ReadAt = clock.GetUtcNow().UtcDateTime;
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    public async Task<MarkAllReadResultDto> MarkAllReadAsync(CancellationToken ct) =>
        new(await notifications.MarkAllReadAsync(UserId, clock.GetUtcNow().UtcDateTime, ct));

    private Guid UserId => currentUser.UserId!.Value;

    internal static NotificationDto ToDto(Notification n, User? actor) => new(
        n.Id,
        Naming.ToSnakeCase(n.Type.ToString()),
        Naming.ToSnakeCase(n.TargetType.ToString()),
        n.TargetId,
        actor is null ? null : new NotificationActorDto(actor.Id, actor.FullName, actor.AvatarUrl),
        n.ReadAt,
        n.CreatedAt);
}
