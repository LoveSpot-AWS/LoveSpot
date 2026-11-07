using Lovespot.Business.Notifications;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.SignalR;

namespace Lovespot.Api.Hubs;

/// <summary>Đẩy thông báo tới nhóm "user:{id}" của ChatHub, sự kiện "notification".</summary>
public sealed class SignalRNotificationPusher(IHubContext<ChatHub> hub) : INotificationPusher
{
    public const string EventName = "notification";

    public Task PushAsync(Guid recipientId, NotificationDto notification, CancellationToken ct) =>
        hub.Clients.Group($"user:{recipientId}").SendAsync(EventName, notification, ct);
}

/// <summary>
/// Sau khi action chạy xong không lỗi (use case đã commit), đẩy các thông báo mà request tạo ra.
/// Action lỗi thì transaction đã rollback, thông báo không được lưu nên cũng không đẩy.
/// </summary>
public sealed class DispatchNotificationsFilter(INotificationDispatcher dispatcher) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception is null)
        {
            await dispatcher.DispatchPendingAsync(context.HttpContext.RequestAborted);
        }
    }
}
