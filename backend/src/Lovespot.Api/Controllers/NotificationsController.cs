using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>
/// Thông báo của người đang đăng nhập. Thông báo mới còn được đẩy qua SignalR (/hubs/chat, sự kiện "notification").
/// </summary>
[ApiController]
[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController(INotificationService notifications) : ControllerBase
{
    /// <summary>Mới nhất trước; trang sau gửi lại cursor = nextCursor của trang trước.</summary>
    [HttpGet]
    public Task<CursorPage<NotificationDto>> List([FromQuery] ListNotificationsQuery query, CancellationToken ct) =>
        notifications.ListAsync(query, ct);

    [HttpGet("unread-count")]
    public Task<UnreadCountDto> UnreadCount(CancellationToken ct) => notifications.CountUnreadAsync(ct);

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct)
    {
        await notifications.MarkReadAsync(id, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public Task<MarkAllReadResultDto> MarkAllRead(CancellationToken ct) => notifications.MarkAllReadAsync(ct);
}
