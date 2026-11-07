using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Lovespot.Api.Hubs;

/// <summary>
/// Kênh thời gian thực cho tin nhắn và thông báo (module Messaging, Notifications).
/// Gửi tin vẫn đi qua REST để server kiểm tra quyền (BR-MSG-05); hub chỉ đẩy sự kiện xuống client.
/// Mỗi người dùng tự vào nhóm "user:{id}" khi kết nối.
/// </summary>
[Authorize]
public sealed class ChatHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (Context.UserIdentifier is { } userId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
        }

        await base.OnConnectedAsync();
    }
}

/// <summary>SignalR lấy định danh người dùng là users.id (claim do AccountContextMiddleware thêm), không phải sub.</summary>
public sealed class AccountUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User.FindFirst(Auth.JwtClaims.UserId)?.Value;
}
