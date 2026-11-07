using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Thông báo kèm tài khoản người gây ra; Actor null khi thông báo đến từ hệ thống.</summary>
public sealed record NotificationWithActor(Notification Notification, User? Actor);

/// <summary>Truy cập notifications. Bảng không bật nhật ký (BR-ADM-09).</summary>
public interface INotificationRepository
{
    void Add(Notification notification);

    /// <summary>
    /// Thông báo của người nhận, mới nhất trước. Có con trỏ thì chỉ lấy dòng đứng sau con trỏ
    /// theo thứ tự (created_at, id) giảm dần.
    /// </summary>
    Task<IReadOnlyList<NotificationWithActor>> ListAsync(
        Guid recipientId, DateTime? beforeCreatedAt, Guid? beforeId, int take, CancellationToken ct);

    Task<int> CountUnreadAsync(Guid recipientId, CancellationToken ct);

    Task<Notification?> GetForUpdateAsync(Guid id, Guid recipientId, CancellationToken ct);

    /// <summary>Người nhận đang có thông báo chưa đọc cùng loại và cùng đối tượng.</summary>
    Task<bool> HasUnreadAsync(
        Guid recipientId, NotificationType type, NotificationTargetType targetType, Guid targetId, CancellationToken ct);

    /// <summary>Đánh dấu đã đọc thông báo chưa đọc cùng loại và cùng đối tượng; chạy ngay một câu UPDATE.</summary>
    Task<int> MarkReadByTargetAsync(
        Guid recipientId, NotificationType type, NotificationTargetType targetType, Guid targetId, DateTime readAt,
        CancellationToken ct);

    /// <summary>Đánh dấu đã đọc mọi thông báo chưa đọc, chạy ngay một câu UPDATE (không chờ SaveChanges).</summary>
    Task<int> MarkAllReadAsync(Guid recipientId, DateTime readAt, CancellationToken ct);
}

public sealed class NotificationRepository(AppDbContext db) : INotificationRepository
{
    public void Add(Notification notification) => db.Notifications.Add(notification);

    public async Task<IReadOnlyList<NotificationWithActor>> ListAsync(
        Guid recipientId, DateTime? beforeCreatedAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.Notifications.AsNoTracking().Where(n => n.RecipientId == recipientId);
        if (beforeCreatedAt is { } createdAt && beforeId is { } id)
        {
            // So sánh theo bộ (created_at, id), khớp index (recipient_id, created_at, id).
            query = query.Where(n => EF.Functions.LessThan(
                ValueTuple.Create(n.CreatedAt, n.Id), ValueTuple.Create(createdAt, id)));
        }

        var rows =
            from n in query
            join u in db.Users.IgnoreQueryFilters() on n.ActorId equals (Guid?)u.Id into actors
            from u in actors.DefaultIfEmpty()
            orderby n.CreatedAt descending, n.Id descending
            select new NotificationWithActor(n, u);

        return await rows.Take(take).ToListAsync(ct);
    }

    public Task<int> CountUnreadAsync(Guid recipientId, CancellationToken ct) =>
        db.Notifications.CountAsync(n => n.RecipientId == recipientId && n.ReadAt == null, ct);

    public Task<Notification?> GetForUpdateAsync(Guid id, Guid recipientId, CancellationToken ct) =>
        db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.RecipientId == recipientId, ct);

    public Task<bool> HasUnreadAsync(
        Guid recipientId, NotificationType type, NotificationTargetType targetType, Guid targetId, CancellationToken ct) =>
        db.Notifications.AnyAsync(n => n.RecipientId == recipientId && n.ReadAt == null
            && n.Type == type && n.TargetType == targetType && n.TargetId == targetId, ct);

    public Task<int> MarkReadByTargetAsync(
        Guid recipientId, NotificationType type, NotificationTargetType targetType, Guid targetId, DateTime readAt,
        CancellationToken ct) =>
        db.Notifications
            .Where(n => n.RecipientId == recipientId && n.ReadAt == null
                && n.Type == type && n.TargetType == targetType && n.TargetId == targetId)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, readAt), ct);

    public Task<int> MarkAllReadAsync(Guid recipientId, DateTime readAt, CancellationToken ct) =>
        db.Notifications
            .Where(n => n.RecipientId == recipientId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, readAt), ct);
}
