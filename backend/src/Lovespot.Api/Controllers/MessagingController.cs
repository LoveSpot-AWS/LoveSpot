using Lovespot.Api.Auth;
using Lovespot.Business.Common;
using Lovespot.Business.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>
/// Module Messaging (UC-MSG). Tài khoản phải active; vai trò và quyền gửi kiểm tra ở lớp Business (BR-MSG-05).
/// Tin mới đẩy qua SignalR (/hubs/chat): "message", "message_deleted", "conversation_read".
/// </summary>
[ApiController]
[Authorize]
public sealed class MessagingController(IMessagingService messaging) : ControllerBase
{
    /// <summary>Member: với người dùng và với Shop. Shop: với khách của quán. Mới nhất trước, phân trang theo con trỏ.</summary>
    [HttpGet("api/conversations")]
    public Task<CursorPage<ConversationDto>> List([FromQuery] ListConversationsQuery query, CancellationToken ct) =>
        messaging.ListConversationsAsync(query, ct);

    /// <summary>Số tin chưa đọc cho huy hiệu tin nhắn.</summary>
    [HttpGet("api/conversations/unread-count")]
    public Task<UnreadMessagesDto> UnreadCount(CancellationToken ct) => messaging.CountUnreadAsync(ct);

    /// <summary>Mở cuộc trò chuyện với người đã match hoặc đã kết nối; đã có thì trả cái cũ (BR-MSG-01, BR-MSG-02).</summary>
    [HttpPost("api/conversations/direct")]
    public Task<ConversationDto> StartDirect(StartDirectConversationRequest request, CancellationToken ct) =>
        messaging.StartDirectAsync(request, ct);

    /// <summary>Mở cuộc trò chuyện với Shop đã duyệt (BR-MSG-04, BR-MSG-08).</summary>
    [HttpPost("api/conversations/shop")]
    public Task<ConversationDto> StartWithShop(StartShopConversationRequest request, CancellationToken ct) =>
        messaging.StartWithShopAsync(request, ct);

    /// <summary>Shop nhắn trước cho khách có đơn đặt chỗ với quán (BR-MSG-09).</summary>
    [HttpPost("api/shop/conversations")]
    [Authorize(Policy = Policies.ShopOnly)]
    public Task<ConversationDto> StartWithCustomer(StartCustomerConversationRequest request, CancellationToken ct) =>
        messaging.StartWithCustomerAsync(request, ct);

    [HttpGet("api/conversations/{id:guid}")]
    public Task<ConversationDto> Get(Guid id, CancellationToken ct) => messaging.GetConversationAsync(id, ct);

    /// <summary>Mới nhất trước; trang sau gửi cursor = nextCursor. Tin đã xóa có isDeleted = true, không có content.</summary>
    [HttpGet("api/conversations/{id:guid}/messages")]
    public Task<CursorPage<MessageDto>> Messages(Guid id, [FromQuery] ListMessagesQuery query, CancellationToken ct) =>
        messaging.ListMessagesAsync(id, query, ct);

    [HttpPost("api/conversations/{id:guid}/messages")]
    public Task<MessageDto> Send(Guid id, SendMessageRequest request, CancellationToken ct) =>
        messaging.SendAsync(id, request, ct);

    /// <summary>Đánh dấu đã đọc tin của bên kia và thông báo "message" của cuộc trò chuyện (BR-MSG-11).</summary>
    [HttpPost("api/conversations/{id:guid}/read")]
    public Task<MarkReadResultDto> Read(Guid id, CancellationToken ct) => messaging.MarkReadAsync(id, ct);

    /// <summary>Xóa tin của mình (xóa mềm, BR-MSG-06, BR-MSG-12).</summary>
    [HttpDelete("api/messages/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await messaging.DeleteMessageAsync(id, ct);
        return NoContent();
    }
}
