namespace Lovespot.DataAccess.Entities;

// Module Messaging (UC-MSG): conversations, messages (ERD bản 12).

public enum ConversationType
{
    Direct,
    Shop,
}

/// <summary>
/// Bảng conversations. direct: giữa hai người dùng (user1_id, user2_id), mỗi cặp đúng một cuộc trò chuyện (BR-MSG-01).
/// shop: giữa khách (user1_id) và một Shop (shop_id), mỗi khách một cuộc trò chuyện với mỗi Shop (BR-MSG-04);
/// phía Shop là tài khoản shops.owner_user_id, nên không cần cột người nhận (Bàn giao: quyết định "Nhắn tin").
/// </summary>
public class Conversation : Entity
{
    public ConversationType Type { get; set; }
    public Guid User1Id { get; set; }
    public Guid? User2Id { get; set; }
    public Guid? ShopId { get; set; }
    public DateTime? LastMessageAt { get; set; }
}

/// <summary>Bảng messages. Xóa mềm để tin đã bị báo cáo vẫn còn làm bằng chứng (BR-MSG-06).</summary>
public class Message : Entity, ISoftDeletable
{
    public Guid ConversationId { get; set; }
    public Guid SenderId { get; set; }
    public required string Content { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}
