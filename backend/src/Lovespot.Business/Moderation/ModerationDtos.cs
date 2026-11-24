using FluentValidation;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;

namespace Lovespot.Business.Moderation;

// ---------- DTO ----------

/// <param name="Severity">"low", "medium", "high", "critical".</param>
/// <param name="DefaultAction">"warning", "suspend", "ban".</param>
public sealed record ViolationTypeDto(int Id, string Name, string Severity, string DefaultAction);

/// <summary>Báo cáo nhìn từ người báo cáo: có ghi chú kết quả, không có hình phạt cụ thể (BR-MOD-16).</summary>
/// <param name="Status">"open", "resolved", "rejected".</param>
public sealed record MyReportDto(
    Guid Id, string TargetType, Guid TargetId, string Reason, string Status, string? ResolutionNote,
    DateTime CreatedAt, DateTime? ResolvedAt);

/// <param name="Source">"user" hoặc "system" (cờ tự động, BR-MOD-14).</param>
public sealed record AdminReportDto(
    Guid Id,
    string Source,
    string TargetType,
    Guid TargetId,
    string Reason,
    string Status,
    UserLiteDto? Reporter,
    string? ResolutionNote,
    Guid? HandledBy,
    DateTime CreatedAt,
    DateTime? ResolvedAt);

/// <param name="Summary">Tóm tắt đối tượng: tên người, nội dung bài, bình luận, tin nhắn, tên địa điểm, thông tin đơn.</param>
/// <param name="State">Trạng thái hiện tại của đối tượng nếu có (ví dụ bài "hidden", bình luận "deleted").</param>
public sealed record ReportTargetDto(string Type, Guid Id, bool Exists, string? Summary, string? State);

/// <summary>Người vi phạm và các số đếm để Staff cân nhắc (BR-MOD-06, BR-BKG-11, BR-BKG-16).</summary>
/// <param name="ViolationCount">Số lần bị xử phạt, bỏ các lần được gỡ do kháng nghị được chấp nhận.</param>
/// <param name="NoShowCount">Số lần không đến trong cửa sổ moderation.no_show_window_days.</param>
/// <param name="ShopCancelCount">Số lần Shop hủy đơn đã xác nhận trong cửa sổ moderation.shop_cancel_window_days.</param>
public sealed record OffenderDto(
    UserLiteDto User, string Role, string Status, int ViolationCount, int NoShowCount, int ShopCancelCount);

/// <param name="IsReported">Đây là tin bị báo cáo.</param>
/// <param name="Content">Staff thấy cả nội dung tin đã bị xóa (giữ làm bằng chứng, BR-MSG-06).</param>
public sealed record ContextMessageDto(
    Guid Id, Guid SenderId, string SenderName, string? Content, bool IsDeleted, bool IsReported, DateTime CreatedAt);

/// <param name="Context">Báo cáo tin nhắn: tin bị báo cáo kèm 5 tin trước, 5 tin sau (BR-MSG-07). Báo cáo đơn đặt chỗ:
/// cuộc trò chuyện giữa khách và quán, 50 tin gần nhất (BR-BKG-12).</param>
public sealed record ReportDetailDto(
    AdminReportDto Report,
    ReportTargetDto Target,
    OffenderDto? Offender,
    IReadOnlyList<ContextMessageDto> Context,
    IReadOnlyList<SanctionDto> Sanctions);

public sealed record AppealDto(
    Guid Id, Guid SanctionId, Guid UserId, string Content, string Status, string? Response, DateTime CreatedAt, DateTime? HandledAt);

/// <summary>Kháng nghị trên web quản trị: kèm người kháng nghị và xử phạt gốc (loại, lý do, thời hạn, các lần kháng nghị trước).</summary>
/// <param name="UserStatus">Trạng thái tài khoản hiện tại: "active", "deactivated", "suspended", "banned".</param>
/// <param name="CanHandle">Người đang xem xử lý được: kháng nghị ban vĩnh viễn chỉ Admin (BR-MOD-10).</param>
public sealed record AdminAppealDto(
    Guid Id,
    Guid SanctionId,
    Guid UserId,
    string Content,
    string Status,
    string? Response,
    DateTime CreatedAt,
    DateTime? HandledAt,
    UserLiteDto? User,
    string? UserStatus,
    SanctionDto? Sanction,
    bool CanHandle);

/// <param name="Type">"warning", "suspend", "ban".</param>
/// <param name="LiftType">"wrong_decision" (Xử sai, không tính vào số lần vi phạm) hoặc "early_lift" (Gỡ sớm, vẫn tính); trống
/// khi chưa gỡ (BR-MOD-07).</param>
/// <param name="InEffect">Chưa gỡ và chưa hết hạn.</param>
public sealed record SanctionDto(
    Guid Id,
    Guid UserId,
    int ViolationTypeId,
    string ViolationName,
    string Type,
    string Reason,
    Guid? ReportId,
    DateTime StartAt,
    DateTime? EndAt,
    DateTime? LiftedAt,
    string? LiftReason,
    string? LiftType,
    bool InEffect,
    int AppealsUsed,
    IReadOnlyList<AppealDto> Appeals);

// ---------- Request ----------

/// <param name="TargetType">"user", "post", "comment", "place", "message", "booking" (BR-MOD-01).</param>
public sealed record CreateReportRequest(string? TargetType, Guid TargetId, string? Reason);

/// <param name="Type">"warning", "suspend" (Staff) hoặc "ban" (chỉ Admin, BR-MOD-03).</param>
/// <param name="DurationDays">Bắt buộc với suspend, 1–365 ngày.</param>
public sealed record SanctionRequest(int ViolationTypeId, string? Type, int? DurationDays, string? Reason);

/// <param name="Note">Ghi chú kết quả, bắt buộc; người báo cáo thấy (BR-MOD-16).</param>
/// <param name="HideContent">Ẩn bài, xóa mềm bình luận, ẩn địa điểm.</param>
/// <param name="Sanction">Xử phạt người vi phạm (không áp dụng cho báo cáo địa điểm, BR-MOD-02).</param>
public sealed record ResolveReportRequest(string? Note, bool HideContent, SanctionRequest? Sanction);

public sealed record RejectReportRequest(string? Note);

/// <param name="LiftType">"wrong_decision" (Xử sai) hoặc "early_lift" (Gỡ sớm), bắt buộc (BR-MOD-07).</param>
public sealed record LiftSanctionRequest(string? LiftType, string? Reason);

public sealed record CreateAppealRequest(string? Content);

/// <param name="Response">Bắt buộc khi từ chối; người kháng nghị thấy (BR-MOD-16).</param>
public sealed record HandleAppealRequest(string? Response);

public sealed record CreateViolationTypeRequest(string? Name, string? Severity, string? DefaultAction);

public sealed record UpdateViolationTypeRequest(string? Name, string? Severity, string? DefaultAction);

/// <param name="Status">"open" (mặc định), "resolved", "rejected" hoặc "all".</param>
/// <param name="Source">"user" hoặc "system".</param>
public sealed record AdminReportsQuery(
    string? Status = null, string? Source = null, string? TargetType = null, int Page = 1, int PageSize = 20);

/// <param name="Status">"pending" (mặc định), "accepted", "rejected" hoặc "all".</param>
public sealed record AdminAppealsQuery(string? Status = null, int Page = 1, int PageSize = 20);

// ---------- Validation ----------

internal static class ModerationLimits
{
    public static readonly string[] TargetTypes = ["user", "post", "comment", "place", "message", "booking"];
    public static readonly string[] SanctionTypes = ["warning", "suspend", "ban"];
    public static readonly string[] Severities = ["low", "medium", "high", "critical"];
    public static readonly string[] LiftTypes = ["wrong_decision", "early_lift"];

    public static bool Text(string? s, int max) => s is not null && s.Trim().Length >= 1 && s.Trim().Length <= max;
}

public sealed class CreateReportRequestValidator : AbstractValidator<CreateReportRequest>
{
    public CreateReportRequestValidator()
    {
        RuleFor(x => x.TargetType).Must(t => ModerationLimits.TargetTypes.Contains(t))
            .WithMessage("Đối tượng là user, post, comment, place, message hoặc booking.");
        RuleFor(x => x.TargetId).NotEmpty();
        RuleFor(x => x.Reason).Must(r => ModerationLimits.Text(r, 1000)).WithMessage("Lý do báo cáo từ 1 đến 1000 ký tự.");
    }
}

public sealed class SanctionRequestValidator : AbstractValidator<SanctionRequest>
{
    public SanctionRequestValidator()
    {
        RuleFor(x => x.ViolationTypeId).GreaterThan(0);
        RuleFor(x => x.Type).Must(t => ModerationLimits.SanctionTypes.Contains(t)).WithMessage("Mức xử phạt là warning, suspend hoặc ban.");
        RuleFor(x => x.Reason).Must(r => ModerationLimits.Text(r, 1000)).WithMessage("Lý do xử phạt từ 1 đến 1000 ký tự.");
        RuleFor(x => x.DurationDays).NotNull().InclusiveBetween(1, 365).When(x => x.Type == "suspend")
            .WithMessage("Khóa có thời hạn từ 1 đến 365 ngày.");
        RuleFor(x => x.DurationDays).Null().When(x => x.Type != "suspend").WithMessage("Chỉ khóa có thời hạn mới có số ngày.");
    }
}

public sealed class ResolveReportRequestValidator : AbstractValidator<ResolveReportRequest>
{
    public ResolveReportRequestValidator()
    {
        RuleFor(x => x.Note).Must(n => ModerationLimits.Text(n, 2000)).WithMessage("Cần ghi chú kết quả (tối đa 2000 ký tự).");
        RuleFor(x => x.Sanction!).SetValidator(new SanctionRequestValidator()).When(x => x.Sanction is not null);
    }
}

public sealed class RejectReportRequestValidator : AbstractValidator<RejectReportRequest>
{
    public RejectReportRequestValidator() =>
        RuleFor(x => x.Note).Must(n => ModerationLimits.Text(n, 2000)).WithMessage("Cần ghi chú khi bác báo cáo (tối đa 2000 ký tự).");
}

public sealed class LiftSanctionRequestValidator : AbstractValidator<LiftSanctionRequest>
{
    /// <summary>BR-MOD-07: gỡ xử phạt phải chọn loại gỡ (Xử sai hoặc Gỡ sớm) và có lý do.</summary>
    public LiftSanctionRequestValidator()
    {
        RuleFor(x => x.LiftType).Must(t => ModerationLimits.LiftTypes.Contains(t))
            .WithMessage("Chọn loại gỡ: wrong_decision (Xử sai) hoặc early_lift (Gỡ sớm).");
        RuleFor(x => x.Reason).Must(r => ModerationLimits.Text(r, 1000)).WithMessage("Cần lý do gỡ xử phạt (tối đa 1000 ký tự).");
    }
}

public sealed class CreateAppealRequestValidator : AbstractValidator<CreateAppealRequest>
{
    public CreateAppealRequestValidator() =>
        RuleFor(x => x.Content).Must(c => ModerationLimits.Text(c, 2000)).WithMessage("Nội dung kháng nghị từ 1 đến 2000 ký tự.");
}

public sealed class HandleAppealRequestValidator : AbstractValidator<HandleAppealRequest>
{
    public HandleAppealRequestValidator() => RuleFor(x => x.Response).MaximumLength(2000);
}

public sealed class CreateViolationTypeRequestValidator : AbstractValidator<CreateViolationTypeRequest>
{
    public CreateViolationTypeRequestValidator()
    {
        RuleFor(x => x.Name).Must(n => ModerationLimits.Text(n, 100)).WithMessage("Tên loại lỗi từ 1 đến 100 ký tự.");
        RuleFor(x => x.Severity).Must(s => ModerationLimits.Severities.Contains(s)).WithMessage("Mức độ là low, medium, high hoặc critical.");
        RuleFor(x => x.DefaultAction).Must(a => ModerationLimits.SanctionTypes.Contains(a)).WithMessage("Xử phạt mặc định là warning, suspend hoặc ban.");
    }
}

public sealed class UpdateViolationTypeRequestValidator : AbstractValidator<UpdateViolationTypeRequest>
{
    public UpdateViolationTypeRequestValidator()
    {
        RuleFor(x => x.Name).Must(n => ModerationLimits.Text(n, 100)).When(x => x.Name is not null).WithMessage("Tên loại lỗi từ 1 đến 100 ký tự.");
        RuleFor(x => x.Severity).Must(s => ModerationLimits.Severities.Contains(s)).When(x => x.Severity is not null);
        RuleFor(x => x.DefaultAction).Must(a => ModerationLimits.SanctionTypes.Contains(a)).When(x => x.DefaultAction is not null);
    }
}

public sealed class AdminReportsQueryValidator : AbstractValidator<AdminReportsQuery>
{
    public AdminReportsQueryValidator()
    {
        RuleFor(x => x.Status).Must(s => s is null or "open" or "resolved" or "rejected" or "all");
        RuleFor(x => x.Source).Must(s => s is null or "user" or "system");
        RuleFor(x => x.TargetType).Must(t => t is null || ModerationLimits.TargetTypes.Contains(t));
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public sealed class AdminAppealsQueryValidator : AbstractValidator<AdminAppealsQuery>
{
    public AdminAppealsQueryValidator()
    {
        RuleFor(x => x.Status).Must(s => s is null or "pending" or "accepted" or "rejected" or "all");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public static class SanctionRules
{
    /// <summary>Giá trị đã qua <see cref="LiftSanctionRequestValidator"/>.</summary>
    public static SanctionLiftType ParseLiftType(string liftType) =>
        liftType == "wrong_decision" ? SanctionLiftType.WrongDecision : SanctionLiftType.EarlyLift;
}
