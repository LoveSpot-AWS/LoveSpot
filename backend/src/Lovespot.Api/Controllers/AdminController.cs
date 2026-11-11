using Lovespot.Api.Auth;
using Lovespot.Business.Admin;
using Lovespot.Business.Admin.Restore;
using Lovespot.Business.Common;
using Lovespot.Business.Places;
using Lovespot.Business.Social;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>
/// Module Admin, chỉ Admin (BR-ADM-01, BR-ADM-05): tài khoản và Staff (UC-ADM-01), tham số vận hành (BR-ADM-12),
/// thống kê (UC-ADM-02), nhật ký (UC-ADM-03) và khôi phục từ nhật ký (UC-ADM-04).
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = Policies.AdminOnly)]
public sealed class AdminController(
    IAdminUserService users,
    ISettingsService settings,
    IStatsService stats,
    IAuditLogService audit) : ControllerBase
{
    // ---------- Tài khoản, Staff ----------

    [HttpGet("users")]
    public Task<PageResult<AdminUserDto>> Users([FromQuery] AdminUsersQuery query, CancellationToken ct) =>
        users.SearchAsync(query, ct);

    [HttpGet("users/{id:guid}")]
    public Task<AdminUserDetailDto> UserDetail(Guid id, CancellationToken ct) => users.GetAsync(id, ct);

    /// <summary>BR-ADM-13: tạo tài khoản đăng nhập (Cognito gửi mật khẩu tạm) và dòng users vai trò staff.</summary>
    [HttpPost("staff")]
    public Task<AdminUserDetailDto> CreateStaff(CreateStaffRequest request, CancellationToken ct) =>
        users.CreateStaffAsync(request, ct);

    [HttpPatch("staff/{id:guid}")]
    public Task<AdminUserDetailDto> UpdateStaff(Guid id, UpdateStaffRequest request, CancellationToken ct) =>
        users.UpdateStaffAsync(id, request, ct);

    [HttpPost("staff/{id:guid}/disable")]
    public Task<AdminUserDetailDto> DisableStaff(Guid id, CancellationToken ct) => users.DisableStaffAsync(id, ct);

    [HttpPost("staff/{id:guid}/enable")]
    public Task<AdminUserDetailDto> EnableStaff(Guid id, CancellationToken ct) => users.EnableStaffAsync(id, ct);

    // ---------- Tham số vận hành ----------

    [HttpGet("settings")]
    public Task<IReadOnlyList<SettingDto>> Settings(CancellationToken ct) => settings.ListAsync(ct);

    [HttpPut("settings/{key}")]
    public Task<SettingDto> UpdateSetting(string key, UpdateSettingRequest request, CancellationToken ct) =>
        settings.UpdateAsync(key, request, ct);

    // ---------- Thống kê ----------

    [HttpGet("stats/overview")]
    public Task<StatsOverviewDto> Overview([FromQuery] StatsQuery query, CancellationToken ct) => stats.OverviewAsync(query, ct);

    [HttpGet("stats/series")]
    public Task<StatsSeriesDto> Series([FromQuery] StatsSeriesQuery query, CancellationToken ct) => stats.SeriesAsync(query, ct);

    // ---------- Nhật ký, khôi phục ----------

    [HttpGet("audit-logs")]
    public Task<CursorPage<AuditLogDto>> AuditLogs([FromQuery] AuditLogsQuery query, CancellationToken ct) =>
        audit.ListAsync(query, ct);

    [HttpGet("audit-logs/tables")]
    public Task<IReadOnlyList<AuditTableDto>> AuditTables(CancellationToken ct) => audit.ListTablesAsync(ct);

    [HttpGet("audit-logs/{id:long}")]
    public Task<AuditLogDetailDto> AuditLog(long id, CancellationToken ct) => audit.GetAsync(id, ct);

    /// <summary>Xem trước bản so sánh và các xung đột; gửi kèm lựa chọn để xem kết quả sau khi xử lý (BR-ADM-06).</summary>
    [HttpPost("audit-logs/{id:long}/restore/preview")]
    public Task<RestorePlanDto> Preview(long id, RestorePreviewRequest? request, CancellationToken ct) =>
        audit.PreviewAsync(id, request ?? new RestorePreviewRequest(null), ct);

    /// <summary>Khôi phục trọn vẹn hoặc hủy toàn bộ; bắt buộc lý do và phiên bản kế hoạch đã xem trước.</summary>
    [HttpPost("audit-logs/{id:long}/restore")]
    public Task<RestoreResultDto> Restore(long id, RestoreRequest request, CancellationToken ct) =>
        audit.RestoreAsync(id, request, ct);
}

/// <summary>BR-PLC-15: Staff và Admin sửa mọi thông tin địa điểm và ẩn, hiện địa điểm.</summary>
[ApiController]
[Route("api/admin/places")]
[Authorize(Policy = Policies.StaffOrAdmin)]
public sealed class AdminPlacesController(IPlaceEditService placeEdits) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<AdminPlaceDto>> List([FromQuery] AdminPlacesQuery query, CancellationToken ct) =>
        placeEdits.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<AdminPlaceDto> Get(Guid id, CancellationToken ct) => placeEdits.GetAsync(id, ct);

    [HttpPatch("{id:guid}")]
    public Task<AdminPlaceDto> Update(Guid id, UpdatePlaceRequest request, CancellationToken ct) =>
        placeEdits.UpdateAsync(id, request, ct);
}

/// <summary>BR-SOC-14: Admin quản lý loại reaction (thêm, sửa tên và biểu tượng, ngừng dùng, dùng lại; không xóa).</summary>
[ApiController]
[Route("api/admin/reaction-types")]
[Authorize(Policy = Policies.AdminOnly)]
public sealed class AdminReactionTypesController(IReactionTypeAdminService reactionTypes) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<AdminReactionTypeDto>> List(CancellationToken ct) => reactionTypes.ListAsync(ct);

    [HttpPost]
    public Task<AdminReactionTypeDto> Create(CreateReactionTypeRequest request, CancellationToken ct) =>
        reactionTypes.CreateAsync(request, ct);

    [HttpPatch("{id:int}")]
    public Task<AdminReactionTypeDto> Update(int id, UpdateReactionTypeRequest request, CancellationToken ct) =>
        reactionTypes.UpdateAsync(id, request, ct);

    [HttpPost("{id:int}/deactivate")]
    public Task<AdminReactionTypeDto> Deactivate(int id, CancellationToken ct) => reactionTypes.SetActiveAsync(id, false, ct);

    [HttpPost("{id:int}/activate")]
    public Task<AdminReactionTypeDto> Activate(int id, CancellationToken ct) => reactionTypes.SetActiveAsync(id, true, ct);
}
