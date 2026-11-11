using FluentValidation;

namespace Lovespot.Business.Messaging;

/// <summary>
/// Một bên của cuộc trò chuyện. Kind "user": Id là users.id. Kind "shop": Id là shops.id, UserId là tài khoản chủ quán;
/// tên và ảnh là tên doanh nghiệp và ảnh đầu tiên của địa điểm (BR-MSG-04).
/// </summary>
public sealed record ParticipantDto(string Kind, Guid Id, Guid UserId, string Name, string? ImageUrl);

/// <param name="Content">Null khi tin đã bị xóa (BR-MSG-12).</param>
public sealed record MessageDto(
    Guid Id,
    Guid ConversationId,
    ParticipantDto Sender,
    string? Content,
    bool IsDeleted,
    DateTime? ReadAt,
    DateTime CreatedAt);

/// <param name="Type">"direct" hoặc "shop".</param>
/// <param name="Counterpart">Bên kia, nhìn từ người gọi.</param>
/// <param name="CannotSendReason">
/// Khi CanSend = false: "no_relationship", "blocked", "shop_unavailable", "customer_unavailable" hoặc "customer_not_eligible".
/// </param>
public sealed record ConversationDto(
    Guid Id,
    string Type,
    ParticipantDto Counterpart,
    MessageDto? LastMessage,
    int UnreadCount,
    bool CanSend,
    string? CannotSendReason,
    DateTime? LastMessageAt);

/// <summary>Sự kiện realtime "conversation_read": bên kia đã đọc tới thời điểm ReadAt.</summary>
public sealed record ConversationReadDto(Guid ConversationId, Guid ReaderId, DateTime ReadAt);

/// <summary>Sự kiện realtime "message_deleted".</summary>
public sealed record MessageDeletedDto(Guid ConversationId, Guid MessageId);

public sealed record MarkReadResultDto(int Updated);

/// <param name="Cursor">NextCursor của trang trước; bỏ trống để lấy trang đầu.</param>
public sealed record ListConversationsQuery(string? Cursor = null, int Limit = 20);

/// <param name="Cursor">NextCursor của trang trước (tin cũ hơn); bỏ trống để lấy tin mới nhất.</param>
public sealed record ListMessagesQuery(string? Cursor = null, int Limit = 30);

public sealed record StartDirectConversationRequest(Guid UserId);

public sealed record StartShopConversationRequest(Guid ShopId);

public sealed record StartCustomerConversationRequest(Guid UserId);

public sealed record SendMessageRequest(string? Content);

public sealed class ListConversationsQueryValidator : AbstractValidator<ListConversationsQuery>
{
    public ListConversationsQueryValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 50);
}

public sealed class ListMessagesQueryValidator : AbstractValidator<ListMessagesQuery>
{
    public ListMessagesQueryValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 100);
}

public sealed class StartDirectConversationRequestValidator : AbstractValidator<StartDirectConversationRequest>
{
    public StartDirectConversationRequestValidator() => RuleFor(x => x.UserId).NotEmpty();
}

public sealed class StartShopConversationRequestValidator : AbstractValidator<StartShopConversationRequest>
{
    public StartShopConversationRequestValidator() => RuleFor(x => x.ShopId).NotEmpty();
}

public sealed class StartCustomerConversationRequestValidator : AbstractValidator<StartCustomerConversationRequest>
{
    public StartCustomerConversationRequestValidator() => RuleFor(x => x.UserId).NotEmpty();
}

public sealed class SendMessageRequestValidator : AbstractValidator<SendMessageRequest>
{
    /// <summary>BR-MSG-13: chỉ chữ, 1–2000 ký tự sau khi bỏ khoảng trắng đầu cuối.</summary>
    public const int MaxLength = 2000;

    public SendMessageRequestValidator()
    {
        RuleFor(x => x.Content)
            .Must(c => c is not null && c.Trim().Length is >= 1 and <= MaxLength)
            .WithMessage($"Tin nhắn từ 1 đến {MaxLength} ký tự.");
    }
}

/// <param name="Messages">Tổng tin chưa đọc.</param>
/// <param name="Conversations">Số cuộc trò chuyện có tin chưa đọc.</param>
public sealed record UnreadMessagesDto(int Messages, int Conversations);
