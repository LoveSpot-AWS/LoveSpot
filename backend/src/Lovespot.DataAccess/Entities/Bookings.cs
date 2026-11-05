namespace Lovespot.DataAccess.Entities;

// Module Bookings (UC-BKG): bookings (ERD bản 12).

public enum BookingStatus
{
    Pending,
    Confirmed,
    Rejected,
    Cancelled,
    Done,
    NoShow,
}

/// <summary>Ai hủy đơn: khách, Shop (BR-BKG-14) hoặc hệ thống tự đóng đơn quá giờ (BR-BKG-09).</summary>
public enum BookingCancelledBy
{
    User,
    Shop,
    System,
}

/// <summary>
/// Bảng bookings. Mức cọc được tính và chốt lúc đặt vào deposit_amount (BR-BKG-03); Lovespot không thu,
/// giữ hay hoàn cọc (BR-BKG-04). Đặt từ chặng plan thì gắn plan_item_id (BR-BKG-10).
/// </summary>
public class Booking : Entity, IHasUpdatedAt
{
    public Guid UserId { get; set; }
    public Guid ShopId { get; set; }
    public Guid? PlanItemId { get; set; }
    public DateTime BookingTime { get; set; }
    public int PartySize { get; set; }
    public int DepositAmount { get; set; }
    public BookingStatus Status { get; set; } = BookingStatus.Pending;
    public BookingCancelledBy? CancelledBy { get; set; }
    public string? CancelReason { get; set; }
    public string? Note { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
