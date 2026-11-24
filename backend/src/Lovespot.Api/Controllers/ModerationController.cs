using Lovespot.Api.Auth;
using Lovespot.Business.Common;
using Lovespot.Business.Moderation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>Module Moderation, phía người dùng (UC-MOD-01, UC-MOD-06).</summary>
[ApiController]
public sealed class ModerationController(IReportService reports, ISanctionService sanctions, IAppealService appeals)
    : ControllerBase
{
    /// <summary>Báo cáo người dùng, bài, bình luận, địa điểm, tin nhắn, đơn đặt chỗ (BR-MOD-01).</summary>
    [HttpPost("api/reports")]
    [Authorize]
    public Task<MyReportDto> Report(CreateReportRequest request, CancellationToken ct) => reports.CreateAsync(request, ct);

    /// <summary>Báo cáo đã gửi: trạng thái, ghi chú kết quả; không có hình phạt cụ thể (BR-MOD-16).</summary>
    [HttpGet("api/me/reports")]
    [Authorize]
    public Task<PageResult<MyReportDto>> MyReports([FromQuery] PageQuery page, CancellationToken ct) =>
        reports.ListMineAsync(page, ct);

    /// <summary>Xử phạt của tôi; tài khoản bị khóa cũng gọi được (BR-MOD-09).</summary>
    [HttpGet("api/me/sanctions")]
    [Authorize(Policy = Policies.AccountReadable)]
    public Task<IReadOnlyList<SanctionDto>> MySanctions(CancellationToken ct) => sanctions.ListMineAsync(ct);

    /// <summary>Kháng nghị, tối đa 3 lần mỗi xử phạt (BR-MOD-13); tài khoản bị khóa cũng gọi được (BR-MOD-09).</summary>
    [HttpPost("api/me/sanctions/{id:guid}/appeals")]
    [Authorize(Policy = Policies.AccountReadable)]
    public Task<AppealDto> Appeal(Guid id, CreateAppealRequest request, CancellationToken ct) => appeals.CreateAsync(id, request, ct);

    [HttpGet("api/me/appeals")]
    [Authorize(Policy = Policies.AccountReadable)]
    public Task<IReadOnlyList<AppealDto>> MyAppeals(CancellationToken ct) => appeals.ListMineAsync(ct);
}

/// <summary>
/// Module Moderation, web quản trị (UC-MOD-02..05, UC-MOD-07). Staff và Admin; việc chỉ Admin (ban, gỡ ban, kháng nghị ban,
/// loại lỗi rất nghiêm trọng, danh mục loại lỗi) kiểm tra ở lớp Business (MOD_ADMIN_ONLY).
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = Policies.StaffOrAdmin)]
public sealed class AdminModerationController(IReportService reports, ISanctionService sanctions, IAppealService appeals)
    : ControllerBase
{
    /// <summary>status: open (mặc định), resolved, rejected, all; source: user, system (BR-MOD-14).</summary>
    [HttpGet("reports")]
    public Task<PageResult<AdminReportDto>> Reports([FromQuery] AdminReportsQuery query, CancellationToken ct) =>
        reports.ListAsync(query, ct);

    /// <summary>Kèm người vi phạm, số lần vi phạm (BR-MOD-06), ngữ cảnh tin nhắn (BR-MSG-07) hoặc cuộc trò chuyện của đơn (BR-BKG-12).</summary>
    [HttpGet("reports/{id:guid}")]
    public Task<ReportDetailDto> Report(Guid id, CancellationToken ct) => reports.GetDetailAsync(id, ct);

    [HttpPost("reports/{id:guid}/resolve")]
    public Task<ReportDetailDto> Resolve(Guid id, ResolveReportRequest request, CancellationToken ct) =>
        reports.ResolveAsync(id, request, ct);

    [HttpPost("reports/{id:guid}/reject")]
    public Task<ReportDetailDto> Reject(Guid id, RejectReportRequest request, CancellationToken ct) =>
        reports.RejectAsync(id, request, ct);

    [HttpGet("users/{userId:guid}/sanctions")]
    public Task<IReadOnlyList<SanctionDto>> UserSanctions(Guid userId, CancellationToken ct) => sanctions.ListOfUserAsync(userId, ct);

    /// <summary>Xử phạt trực tiếp: cảnh cáo, khóa (Staff); ban (Admin).</summary>
    [HttpPost("users/{userId:guid}/sanctions")]
    public Task<SanctionDto> Sanction(Guid userId, SanctionRequest request, CancellationToken ct) =>
        sanctions.IssueDirectAsync(userId, request, ct);

    /// <summary>Gỡ sớm, bắt buộc lý do (BR-MOD-07).</summary>
    [HttpPost("sanctions/{id:guid}/lift")]
    public Task<SanctionDto> Lift(Guid id, LiftSanctionRequest request, CancellationToken ct) => sanctions.LiftAsync(id, request, ct);

    /// <summary>status: pending (mặc định), accepted, rejected, all.</summary>
    [HttpGet("appeals")]
    public Task<PageResult<AdminAppealDto>> Appeals([FromQuery] AdminAppealsQuery query, CancellationToken ct) => appeals.ListAsync(query, ct);

    [HttpPost("appeals/{id:guid}/accept")]
    public Task<AppealDto> Accept(Guid id, HandleAppealRequest request, CancellationToken ct) => appeals.AcceptAsync(id, request, ct);

    /// <summary>Bắt buộc lý do (BR-MOD-16).</summary>
    [HttpPost("appeals/{id:guid}/reject")]
    public Task<AppealDto> RejectAppeal(Guid id, HandleAppealRequest request, CancellationToken ct) =>
        appeals.RejectAsync(id, request, ct);

    [HttpGet("violation-types")]
    public Task<IReadOnlyList<ViolationTypeDto>> ViolationTypes(CancellationToken ct) => sanctions.ListViolationTypesAsync(ct);

    [HttpPost("violation-types")]
    public Task<ViolationTypeDto> CreateViolationType(CreateViolationTypeRequest request, CancellationToken ct) =>
        sanctions.CreateViolationTypeAsync(request, ct);

    [HttpPatch("violation-types/{id:int}")]
    public Task<ViolationTypeDto> UpdateViolationType(int id, UpdateViolationTypeRequest request, CancellationToken ct) =>
        sanctions.UpdateViolationTypeAsync(id, request, ct);
}

/// <summary>Công cụ thử Moderation, chỉ ở Development; môi trường khác trả 404.</summary>
[ApiController]
[Route("api/dev/moderation")]
[AllowAnonymous]
public sealed class DevModerationController(IDevModerationTools tools, IWebHostEnvironment env) : ControllerBase
{
    /// <summary>Chạy ngay việc gắn cờ (bình thường mỗi ngày một lần).</summary>
    [HttpPost("raise-flags")]
    public async Task<IActionResult> RaiseFlags(CancellationToken ct) =>
        env.IsDevelopment() ? Ok(new { created = await tools.RaiseFlagsNowAsync(ct) }) : NotFound();

    /// <summary>Chạy ngay việc tự mở khóa hết hạn (bình thường mỗi phút).</summary>
    [HttpPost("reactivate-expired")]
    public async Task<IActionResult> ReactivateExpired(CancellationToken ct) =>
        env.IsDevelopment() ? Ok(new { reactivated = await tools.ReactivateExpiredNowAsync(ct) }) : NotFound();
}
