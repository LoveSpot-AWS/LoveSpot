namespace Lovespot.DataAccess.Entities;

// Module Notifications (dùng chung): notifications (ERD bản 12).

/// <summary>
/// ERD bản 12, thêm place_review_result và shop_review_result cho kết quả duyệt địa điểm, duyệt Shop (BR-PLC-10),
/// và repost khi bài được chia sẻ lại (BR-SOC-13). report_result khi báo cáo có kết quả (BR-MOD-12). Cột type là varchar, không có CHECK, nên thêm giá trị không đổi cấu trúc.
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
    ReportResult,

    /// <summary>BR-PLC-16: Staff ẩn địa điểm của quán; lý do ở places.reject_reason.</summary>
    PlaceHidden,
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
    Report,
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
