using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Admin.Restore;

// ---------- DTO nhật ký ----------

/// <param name="Table">Lọc theo bảng.</param>
/// <param name="RecordId">Lọc theo khóa bản ghi (uuid, số, hoặc JSON khóa ghép đúng như trong nhật ký).</param>
/// <param name="ActorType">user, system, payment_gateway, import, ai.</param>
/// <param name="Action">insert, update, delete, restore.</param>
/// <param name="Cursor">Id của dòng cuối trang trước (NextCursor).</param>
public sealed record AuditLogsQuery(
    string? Table,
    string? RecordId,
    string? ActorType,
    Guid? ActorId,
    string? Action,
    DateTime? From,
    DateTime? To,
    string? Cursor,
    int PageSize = 20);

public sealed record AuditLogDto(
    long Id,
    string Table,
    string? RecordId,
    string Action,
    string ActorType,
    Guid? ActorId,
    long? RestoredFromLogId,
    string? Reason,
    DateTime CreatedAt,
    IReadOnlyList<string> ChangedColumns,
    string? ActorName);

/// <param name="NotRestorableReason">Null khi khôi phục được.</param>
public sealed record AuditLogDetailDto(
    long Id,
    string Table,
    string? RecordId,
    string Action,
    JsonNode? OldData,
    JsonNode? NewData,
    IReadOnlyList<string> ChangedColumns,
    string ActorType,
    Guid? ActorId,
    long? RestoredFromLogId,
    string? Reason,
    DateTime CreatedAt,
    bool Restorable,
    string? NotRestorableReason,
    string? ActorName);

public sealed record AuditTableDto(string Table, bool Restorable, string? NotRestorableReason);

public sealed record RestorePreviewRequest(IReadOnlyList<RestoreResolution>? Resolutions);

/// <param name="Reason">Bắt buộc (BR-ADM-06), ghi vào audit_logs.reason của mọi dòng được khôi phục.</param>
/// <param name="PlanVersion">Lấy từ lần xem trước gần nhất.</param>
public sealed record RestoreRequest(string? Reason, string? PlanVersion, IReadOnlyList<RestoreResolution>? Resolutions);

public sealed record RestoredRecordDto(string Table, string RecordId, string Operation, IReadOnlyList<string> Columns);

public sealed record RestoreResultDto(long LogId, string Reason, IReadOnlyList<RestoredRecordDto> Restored);

public sealed class AuditLogsQueryValidator : AbstractValidator<AuditLogsQuery>
{
    public AuditLogsQueryValidator()
    {
        RuleFor(x => x.Table).MaximumLength(100);
        RuleFor(x => x.RecordId).MaximumLength(500);
        RuleFor(x => x.ActorType).Must(a => a is null or "user" or "system" or "payment_gateway" or "import" or "ai")
            .WithMessage("Người thực hiện không hợp lệ.");
        RuleFor(x => x.Action).Must(a => a is null or "insert" or "update" or "delete" or "restore")
            .WithMessage("Thao tác không hợp lệ.");
        RuleFor(x => x.Cursor).Must(c => c is null || long.TryParse(c, out _)).WithMessage("Con trỏ không hợp lệ.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class RestoreRequestValidator : AbstractValidator<RestoreRequest>
{
    public RestoreRequestValidator()
    {
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Cần nhập lý do.").MaximumLength(1000);
        RuleFor(x => x.PlanVersion).NotEmpty().WithMessage("Cần xem trước bản so sánh trước khi khôi phục.");
        RuleFor(x => x.Resolutions!.Count).LessThanOrEqualTo(500).When(x => x.Resolutions is not null);
    }
}

public interface IAuditLogService
{
    Task<CursorPage<AuditLogDto>> ListAsync(AuditLogsQuery query, CancellationToken ct);
    Task<AuditLogDetailDto> GetAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<AuditTableDto>> ListTablesAsync(CancellationToken ct);
    Task<RestorePlanDto> PreviewAsync(long id, RestorePreviewRequest request, CancellationToken ct);
    Task<RestoreResultDto> RestoreAsync(long id, RestoreRequest request, CancellationToken ct);
}

/// <summary>
/// UC-ADM-03 xem nhật ký, UC-ADM-04 khôi phục (BR-ADM-02..07, BR-ADM-16). Chỉ Admin (BR-ADM-05).
/// Khôi phục: xem trước bản so sánh, xử lý từng xung đột, nhập lý do, rồi chạy trọn vẹn trong một transaction hoặc hủy
/// toàn bộ (BR-ADM-06). Mỗi dòng được ghi lại có action = restore và restored_from_log_id trong nhật ký.
/// </summary>
public sealed class AuditLogService(
    IAuditLogRepository logs,
    IUserRepository users,
    RestorePlanner planner,
    IExclusiveLock locks,
    IAuditActorScope auditActor,
    IValidator<AuditLogsQuery> queryValidator,
    IValidator<RestoreRequest> restoreValidator) : IAuditLogService
{
    /// <summary>Các lần khôi phục chạy lần lượt.</summary>
    public const long RestoreLockKey = 7102;

    public async Task<CursorPage<AuditLogDto>> ListAsync(AuditLogsQuery query, CancellationToken ct)
    {
        await queryValidator.ValidateAndThrowAsync(query, ct);
        var rows = await logs.ListAsync(
            new AuditLogFilter(query.Table, query.RecordId, query.ActorType, query.ActorId, query.Action, query.From, query.To),
            query.Cursor is null ? null : long.Parse(query.Cursor), query.PageSize + 1, ct);
        var shown = rows.Take(query.PageSize).ToList();
        var names = await ActorNamesAsync(shown, ct);
        var items = shown.Select(r => new AuditLogDto(
            r.Id, r.TableName, r.RecordId, r.Action, r.ActorType, r.ActorId, r.RestoredFromLogId, r.Reason, r.CreatedAt,
            ChangedColumns(r), r.ActorId is { } a ? names.GetValueOrDefault(a) : null)).ToList();
        return new CursorPage<AuditLogDto>(items, rows.Count > query.PageSize ? items[^1].Id.ToString() : null);
    }

    public async Task<AuditLogDetailDto> GetAsync(long id, CancellationToken ct)
    {
        var r = await logs.GetAsync(id, ct) ?? throw LogNotFound();
        var why = RestoreCatalog.WhyNotRestorable(r.TableName, r.Action, r.OldData is not null);
        return new AuditLogDetailDto(
            r.Id, r.TableName, r.RecordId, r.Action, Parse(r.OldData), Parse(r.NewData), ChangedColumns(r),
            r.ActorType, r.ActorId, r.RestoredFromLogId, r.Reason, r.CreatedAt, why is null, why,
            r.ActorId is { } a ? (await ActorNamesAsync([r], ct)).GetValueOrDefault(a) : null);
    }

    /// <summary>Họ tên người thực hiện (tài khoản đã xóa thì vẫn có dòng users đã ẩn danh; không còn thì null).</summary>
    private async Task<Dictionary<Guid, string>> ActorNamesAsync(IReadOnlyList<AuditLogRow> rows, CancellationToken ct)
    {
        var ids = rows.Where(r => r.ActorId is not null).Select(r => r.ActorId!.Value).Distinct().ToList();
        return ids.Count == 0 ? [] : (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id, u => u.FullName);
    }

    public async Task<IReadOnlyList<AuditTableDto>> ListTablesAsync(CancellationToken ct) =>
        (await logs.ListAuditedTablesAsync(ct)).Select(t =>
        {
            var why = RestoreCatalog.Find(t) is null ? RestoreCatalog.WhyNotRestorable(t, "update", true) : null;
            return new AuditTableDto(t, why is null, why);
        }).ToList();

    public async Task<RestorePlanDto> PreviewAsync(long id, RestorePreviewRequest request, CancellationToken ct)
    {
        var log = await logs.GetAsync(id, ct) ?? throw LogNotFound();
        return (await planner.BuildAsync(log, request.Resolutions ?? [], forUpdate: false, ct)).ToDto();
    }

    public async Task<RestoreResultDto> RestoreAsync(long id, RestoreRequest request, CancellationToken ct)
    {
        await restoreValidator.ValidateAndThrowAsync(request, ct);
        var log = await logs.GetAsync(id, ct) ?? throw LogNotFound();
        var resolutions = request.Resolutions ?? [];
        var reason = request.Reason!.Trim();
        var restored = new List<RestoredRecordDto>();

        auditActor.WithReason(reason);
        try
        {
            await locks.RunAsync(RestoreLockKey, async c =>
            {
                // Lập lại kế hoạch trong transaction, khóa các dòng hiện có (FOR UPDATE), rồi mới so phiên bản:
                // ai sửa các bản ghi này sau lần xem trước thì phải xem trước lại.
                var plan = await planner.BuildAsync(log, resolutions, forUpdate: true, c);
                if (plan.Version != request.PlanVersion)
                {
                    throw new ConflictException(
                        "ADM_RESTORE_STALE", "Dữ liệu đã thay đổi sau lần xem trước; hãy xem trước lại.",
                        new Dictionary<string, object?> { ["planVersion"] = plan.Version });
                }

                var unresolved = plan.Conflicts.Where(x => x.Resolution is null).Select(x => x.Id).ToList();
                if (unresolved.Count > 0)
                {
                    throw new AppException(
                        "ADM_CONFLICT_UNRESOLVED", "Còn xung đột chưa xử lý hoặc không gỡ được.",
                        details: new Dictionary<string, object?> { ["conflicts"] = unresolved });
                }

                foreach (var step in plan.Steps)
                {
                    var columns = step.WriteColumns;
                    if (columns.Count == 0)
                    {
                        continue;
                    }

                    await logs.MarkRestoreAsync(step.SourceLogId, c);
                    var json = step.Target.ToJsonString();
                    var affected = step.Insert
                        ? await logs.InsertRowAsync(step.Schema, columns, json, c)
                        : await logs.UpdateRowAsync(step.Schema, columns, json, c);
                    if (affected != 1)
                    {
                        throw new ConflictException("ADM_RESTORE_STALE", "Dữ liệu đã thay đổi; hãy xem trước lại.");
                    }

                    restored.Add(new RestoredRecordDto(step.Schema.Table, step.RecordId, step.Insert ? "insert" : "update", columns));
                }

                if (restored.Count == 0)
                {
                    throw new AppException("ADM_NOTHING_TO_RESTORE", "Không có thay đổi nào để khôi phục.");
                }
            }, ct);
        }
        catch (DbException ex)
        {
            // Lỗi cơ sở dữ liệu (ràng buộc…) ở bất kỳ bước nào: transaction đã hủy toàn bộ (BR-ADM-06).
            throw new ConflictException("ADM_RESTORE_FAILED", "Khôi phục thất bại, không có thay đổi nào được ghi: " + ex.Message);
        }

        return new RestoreResultDto(id, reason, restored);
    }

    private static IReadOnlyList<string> ChangedColumns(AuditLogRow r)
    {
        var before = Parse(r.OldData) as JsonObject;
        var after = Parse(r.NewData) as JsonObject;
        if (before is null || after is null)
        {
            return (before ?? after)?.Select(p => p.Key).ToList() ?? [];
        }

        return after.Where(p => !JsonNode.DeepEquals(p.Value, before[p.Key])).Select(p => p.Key).ToList();
    }

    private static JsonNode? Parse(string? json) => json is null ? null : JsonNode.Parse(json);

    private static NotFoundException LogNotFound() => new("ADM_LOG_NOT_FOUND", "Không tìm thấy dòng nhật ký.");
}
