namespace Lovespot.DataAccess.Entities;

// Module Notifications (dùng chung): notifications (ERD bản 12).

/// <summary>
/// ERD bản 12, thêm place_review_result và shop_review_result cho kết quả duyệt địa điểm, duyệt Shop (BR-PLC-10),
/// và repost khi bài được chia sẻ lại (BR-SOC-13). Cột type là varchar, không có CHECK, nên thêm giá trị không đổi cấu trúc.
/// Chưa có loại cho kết quả báo cáo: BR-MOD-12 còn ở trạng thái Đề xuất.
/// </summary>
public enum NotificationType
{
    Reaction,
    Comment,
    Reply,
    Mention,
    Follow,
    ConnectionRequest,
    ConnectionAccepted,
    Message,
    Match,
    CoupleInvite,
    CoupleEnded,
    BookingUpdate,
    Sanction,
    AppealResult,
    PlaceReviewResult,
    ShopReviewResult,
    Repost,
}

public enum NotificationTargetType
{
    Post,
    Comment,
    User,
    Shop,
    Connection,
    Conversation,
    Match,
    Couple,
    Booking,
    Sanction,
    Appeal,
    Place,
}

/// <summary>
/// Bảng notifications. Đối tượng là target_type + target_id, không khóa ngoại (liên kết đa hình).
/// actor_id trống khi thông báo đến từ hệ thống (ví dụ tự đóng đơn, BR-BKG-09).
/// </summary>
public class Notification : Entity
{
    public Guid RecipientId { get; set; }
    public Guid? ActorId { get; set; }
    public NotificationType Type { get; set; }
    public NotificationTargetType TargetType { get; set; }
    public Guid? TargetId { get; set; }
    public DateTime? ReadAt { get; set; }
}
