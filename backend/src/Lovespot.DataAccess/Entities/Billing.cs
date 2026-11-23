namespace Lovespot.DataAccess.Entities;

// Module Billing (UC-AI-04..07): packages, subscriptions, payments (ERD bản 12).

public enum PackageTarget
{
    User,
    Shop,
}

/// <summary>
/// Bảng packages: gói dùng chung cho người dùng và Shop; giá 0 là miễn phí; không xóa, chỉ ngừng bán (is_active)
/// (BR-AI-07). ai_quota giữ cột nhưng không đọc từ 20/11/2026 (không giới hạn lượt AI, BR-AI-02; BR-AI-10 tạm không áp dụng).
/// </summary>
public class Package : IHasUpdatedAt
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public PackageTarget Target { get; set; }
    public int Price { get; set; }

    /// <summary>Số ngày hiệu lực. Để trống với gói không hết hạn, như gói Free (BR-AI-03).</summary>
    public int? DurationDays { get; set; }

    public int AiQuota { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>pending: chờ thanh toán; thanh toán thành công thì active (BR-AI-08, Bàn giao: SUBSCRIPTIONS.status).</summary>
public enum SubscriptionStatus
{
    Pending,
    Active,
    Expired,
    Cancelled,
}

/// <summary>Bảng subscriptions: người dùng đăng ký một gói; gói trả phí hết hạn thì expired, về gói Free (BR-AI-03).</summary>
public class Subscription : Entity
{
    public Guid UserId { get; set; }
    public int PackageId { get; set; }
    public DateTime StartAt { get; set; }

    /// <summary>Để trống với gói không hết hạn.</summary>
    public DateTime? EndAt { get; set; }

    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;
}

public enum PaymentStatus
{
    Pending,
    Success,
    Failed,
    Refunded,
}

/// <summary>
/// Bảng payments: chỉ dùng cho mua gói, cọc đặt chỗ đi ngoài hệ thống (BR-BKG-04).
/// Mỗi giao dịch từ cổng chỉ ghi nhận một lần: gateway_txn_id unique (BR-AI-08).
/// </summary>
public class Payment : Entity, IHasUpdatedAt
{
    public Guid UserId { get; set; }
    public Guid SubscriptionId { get; set; }
    public int Amount { get; set; }
    public required string Gateway { get; set; }

    /// <summary>Mã giao dịch của cổng; trống khi cổng chưa trả mã.</summary>
    public string? GatewayTxnId { get; set; }

    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public DateTime? PaidAt { get; set; }
    public DateTime? RefundedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
