namespace Lovespot.DataAccess.Entities;

// Module AiPlans (UC-AI-01..03): ai_requests, date_plans, plan_items (ERD bản 12).
// Chưa có profiles, ai_suggestion_results: cấu trúc chưa chốt.

public enum AiRequestType
{
    Place,
    Plan,
}

/// <summary>
/// Bảng ai_requests: mỗi lần gọi AI một dòng, để đếm lượt theo ngày giờ Việt Nam và phân tích (BR-AI-02, BR-AI-05).
/// Backend (AiPlans) đếm bảng này trước khi gọi couple-ai-api. Lượt của Guest (BR-AI-19) không có user_id mà có
/// client_ip_hash; CHECK: có một trong hai.
/// </summary>
public class AiRequest : Entity
{
    /// <summary>Người gọi; null với lượt của Guest (BR-AI-01).</summary>
    public Guid? UserId { get; set; }

    /// <summary>HMAC-SHA256 của IP Guest (hex, khóa Security:ClientIpHashKey); không lưu IP gốc (BR-AI-19).</summary>
    public string? ClientIpHash { get; set; }

    public AiRequestType Type { get; set; }
    public required string Prompt { get; set; }

    /// <summary>Kết quả AI dạng JSON (jsonb).</summary>
    public string? Response { get; set; }

    public int? TokensUsed { get; set; }
}

/// <summary>
/// Bảng date_plans: plan hẹn hò, của một người hoặc chung của Couple (couple_id) (BR-AI-06).
/// Couple kết thúc thì plan chung chỉ còn xem (BR-MAT-15) – quy tắc ở lớp Business.
/// </summary>
public class DatePlan : Entity, IHasUpdatedAt
{
    public Guid CreatedBy { get; set; }
    public Guid? CoupleId { get; set; }
    public required string Title { get; set; }
    public DateOnly? PlanDate { get; set; }
    public bool GeneratedByAi { get; set; }

    /// <summary>Đã chia sẻ lên tường (BR-AI-06).</summary>
    public bool IsShared { get; set; }

    public DateTime? UpdatedAt { get; set; }
}

/// <summary>Bảng plan_items: các chặng của plan; đặt chỗ từ một chặng thì đơn gắn với chặng (BR-BKG-10).</summary>
public class PlanItem : Entity
{
    public Guid PlanId { get; set; }
    public Guid PlaceId { get; set; }
    public int SortOrder { get; set; }
    public TimeOnly? StartTime { get; set; }
    public string? Note { get; set; }
}
