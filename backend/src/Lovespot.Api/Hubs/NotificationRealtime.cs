using Lovespot.Business.Notifications;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.SignalR;

namespace Lovespot.Api.Hubs;

/// <summary>Đẩy sự kiện (thông báo, tin nhắn) tới nhóm "user:{id}" của ChatHub.</summary>
public sealed class SignalRRealtimePusher(IHubContext<ChatHub> hub) : IRealtimePusher
{
    public Task PushAsync(Guid userId, string eventName, object payload, CancellationToken ct) =>
        hub.Clients.Group($"user:{userId}").SendAsync(eventName, payload, ct);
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
