namespace Lovespot.DataAccess.Entities;

// Module Moderation (UC-MOD): violation_types, reports, user_sanctions, appeals (ERD bản 12).

public enum ViolationSeverity
{
    Low,
    Medium,
    High,
    Critical,
}

/// <summary>Mức xử phạt: dùng cho violation_types.default_action và user_sanctions.type (BR-MOD-03).</summary>
public enum SanctionType
{
    Warning,
    Suspend,
    Ban,
}

/// <summary>Bảng violation_types: loại lỗi; lỗi critical như lừa đảo bị ban ngay (BR-MOD-05).</summary>
public class ViolationType
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public ViolationSeverity Severity { get; set; }
    public SanctionType DefaultAction { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Đối tượng báo cáo được (BR-MOD-01).</summary>
public enum ReportTargetType
{
    User,
    Post,
    Comment,
    Place,
    Message,
    Booking,
}

public enum ReportStatus
{
    Open,
    Resolved,
    Rejected,
}

/// <summary>BR-MOD-14: báo cáo do người dùng gửi, hoặc cờ do hệ thống tự gắn (no_show nhiều lần, Shop hủy nhiều đơn…).</summary>
public enum ReportSource
{
    User,
    System,
}

/// <summary>
/// Bảng reports: báo cáo của người dùng và cờ tự động của hệ thống (BR-MOD-14). Đối tượng là liên kết đa hình
/// target_type + target_id, không có khóa ngoại (Bàn giao: quyết định "Liên kết đa hình").
/// </summary>
public class Report : Entity
{
    /// <summary>Người báo cáo; trống khi source = system.</summary>
    public Guid? ReporterId { get; set; }

    public ReportSource Source { get; set; } = ReportSource.User;
    public ReportTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }
    public required string Reason { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Open;
    public Guid? HandledBy { get; set; }
    public DateTime? ResolvedAt { get; set; }

    /// <summary>Ghi chú kết quả của Staff khi xử lý hoặc bác; người báo cáo thấy, không kèm hình phạt cụ thể (BR-MOD-16).</summary>
    public string? ResolutionNote { get; set; }
}

/// <summary>
/// Bảng user_sanctions: lịch sử xử phạt, không bao giờ xóa; gỡ thì ghi lifted_at, lifted_by, lift_reason, lift_type
/// (BR-MOD-07). Số lần vi phạm đếm bằng truy vấn trên index (user_id, type) trong cửa sổ moderation.violation_window_months,
/// bỏ các lần gỡ vì xử sai (BR-MOD-06).
/// </summary>
public class UserSanction : Entity
{
    public Guid UserId { get; set; }
    public int ViolationTypeId { get; set; }
    public Guid? ReportId { get; set; }
    public SanctionType Type { get; set; }
    public required string Reason { get; set; }

    /// <summary>Staff hoặc Admin ra quyết định; trống khi hệ thống tự cảnh cáo (BR-MOD-04).</summary>
    public Guid? IssuedBy { get; set; }

    public DateTime StartAt { get; set; }

    /// <summary>Hết hạn khóa (suspend); trống với cảnh cáo và ban vĩnh viễn.</summary>
    public DateTime? EndAt { get; set; }

    public DateTime? LiftedAt { get; set; }
    public Guid? LiftedBy { get; set; }
    public string? LiftReason { get; set; }

    /// <summary>BR-MOD-07: loại gỡ, có khi và chỉ khi đã gỡ. Xử sai không tính vào số lần vi phạm, gỡ sớm vẫn tính (BR-MOD-06).</summary>
    public SanctionLiftType? LiftType { get; set; }
}

/// <summary>BR-MOD-07: Xử sai (kháng nghị được chấp nhận cũng ghi loại này) hoặc Gỡ sớm.</summary>
public enum SanctionLiftType
{
    WrongDecision,
    EarlyLift,
}

public enum AppealStatus
{
    Pending,
    Accepted,
    Rejected,
}

/// <summary>Bảng appeals: kháng nghị một lần xử phạt, tối đa 3 lần mỗi xử phạt (BR-MOD-13, kiểm tra ở lớp Business).</summary>
public class Appeal : Entity
{
    public Guid SanctionId { get; set; }
    public Guid UserId { get; set; }
    public required string Content { get; set; }
    public AppealStatus Status { get; set; } = AppealStatus.Pending;
    public Guid? HandledBy { get; set; }
    public DateTime? HandledAt { get; set; }

    /// <summary>Phản hồi của Staff, Admin; bắt buộc khi từ chối, người kháng nghị thấy (BR-MOD-16).</summary>
    public string? Response { get; set; }
}
