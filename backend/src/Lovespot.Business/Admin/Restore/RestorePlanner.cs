using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Admin.Restore;

// ---------- DTO ----------

/// <summary>Các loại xung đột của BR-ADM-06.</summary>
public static class ConflictKinds
{
    /// <summary>Bản ghi đã bị sửa tiếp sau dòng nhật ký được chọn (mỗi cột một xung đột).</summary>
    public const string ModifiedLater = "modified_later";

    /// <summary>Trùng giá trị duy nhất với dòng khác.</summary>
    public const string Unique = "unique";

    /// <summary>Thiếu dữ liệu cha (đã xóa hẳn hoặc xóa mềm).</summary>
    public const string ParentMissing = "parent_missing";

    /// <summary>Đổi cấu trúc: cột mới bắt buộc, giá trị sai kiểu, giá trị enum không còn hợp lệ.</summary>
    public const string Schema = "schema";

    /// <summary>Mâu thuẫn nghiệp vụ.</summary>
    public const string Business = "business";
}

/// <summary>Lựa chọn xử lý xung đột.</summary>
public static class ConflictChoices
{
    /// <summary>modified_later: lấy giá trị trong nhật ký.</summary>
    public const string Restore = "restore";

    /// <summary>modified_later, unique: giữ giá trị hiện tại.</summary>
    public const string Keep = "keep";

    /// <summary>unique, schema, business: Admin nhập giá trị khác (unique: object {cột: giá trị}; còn lại: một giá trị).</summary>
    public const string SetValue = "set_value";

    /// <summary>parent_missing: khôi phục luôn dòng cha trong cùng lần khôi phục.</summary>
    public const string RestoreParent = "restore_parent";

    /// <summary>parent_missing: bỏ liên kết (cột khóa ngoại cho phép trống).</summary>
    public const string SetNull = "set_null";
}

public sealed record RestoreResolution(string ConflictId, string Choice, JsonElement? Value);

/// <param name="Options">Lựa chọn được phép; rỗng nghĩa là không gỡ được, chỉ có thể hủy.</param>
/// <param name="Resolution">Lựa chọn Admin đã gửi cho xung đột này (nếu có và hợp lệ).</param>
/// <param name="LaterLogIds">modified_later: các dòng nhật ký đã sửa cột này sau dòng được chọn.</param>
public sealed record RestoreConflictDto(
    string Id,
    string Kind,
    string Table,
    string RecordId,
    string? Column,
    string Message,
    IReadOnlyList<string> Options,
    JsonNode? Current,
    JsonNode? Target,
    IReadOnlyList<long>? LaterLogIds,
    string? Resolution);

public sealed record RestoreChangeDto(string Column, JsonNode? Current, JsonNode? Target);

/// <param name="Operation">"update" (ghi lại cột) hoặc "insert" (thêm lại dòng đã xóa hẳn).</param>
/// <param name="NotRestored">Cột khác giá trị trong nhật ký nhưng không khôi phục (BR-ADM-07, BR-ADM-16): giữ hiện tại.</param>
/// <param name="Warnings">Thông tin đổi cấu trúc không cần xử lý (cột đã bỏ, cột mới giữ giá trị hiện tại hoặc mặc định).</param>
public sealed record RestoreStepDto(
    string Table,
    string RecordId,
    long SourceLogId,
    string Operation,
    IReadOnlyList<RestoreChangeDto> Changes,
    IReadOnlyList<string> NotRestored,
    IReadOnlyList<string> Warnings);

/// <param name="PlanVersion">Gửi lại khi thực hiện; nhật ký của các bản ghi liên quan đổi thì phải xem trước lại.</param>
/// <param name="Steps">Theo thứ tự thực hiện: dòng cha trước dòng con.</param>
/// <param name="CanExecute">Mọi xung đột đã có lựa chọn hợp lệ và có ít nhất một thay đổi.</param>
public sealed record RestorePlanDto(
    long LogId,
    string PlanVersion,
    bool CanExecute,
    IReadOnlyList<RestoreStepDto> Steps,
    IReadOnlyList<RestoreConflictDto> Conflicts);

// ---------- Kế hoạch nội bộ ----------

/// <summary>Một bước khôi phục, kèm dữ liệu cần để ghi.</summary>
internal sealed class PlanStep
{
    public required TableSchema Schema { get; init; }
    public required string RecordId { get; init; }
    public required long SourceLogId { get; init; }
    public required bool Insert { get; init; }
    public required JsonObject Target { get; init; }
    public required JsonObject? Current { get; init; }
    public List<string> NotRestored { get; } = [];
    public List<string> Warnings { get; } = [];

    /// <summary>Cột sẽ ghi: thêm lại thì mọi cột có trong Target; sửa thì cột khác giá trị hiện tại.</summary>
    public IReadOnlyList<string> WriteColumns => Insert
        ? Target.Select(p => p.Key).ToList()
        : Target.Where(p => p.Key != RestoreCatalog.UpdatedAt && !JsonNode.DeepEquals(p.Value, Current![p.Key]))
            .Select(p => p.Key).ToList();
}

internal sealed class RestorePlan(long logId)
{
    public long LogId { get; } = logId;
    public List<PlanStep> Steps { get; } = [];
    public List<RestoreConflictDto> Conflicts { get; } = [];

    /// <summary>Id nhật ký lớn nhất của từng bản ghi liên quan, để biết có ai sửa tiếp trong lúc Admin xem trước.</summary>
    public SortedDictionary<string, long> Watermarks { get; } = new(StringComparer.Ordinal);

    public string Version => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join("|", Watermarks.Select(w => $"{w.Key}={w.Value}")))))[..16].ToLowerInvariant();

    public bool Has(string table, string recordId) => Steps.Any(s => s.Schema.Table == table && s.RecordId == recordId);

    public bool AllResolved => Conflicts.All(c => c.Resolution is not null);

    public RestorePlanDto ToDto() => new(
        LogId, Version, AllResolved && Steps.Any(s => s.WriteColumns.Count > 0),
        Steps.Select(s => new RestoreStepDto(
            s.Schema.Table, s.RecordId, s.SourceLogId, s.Insert ? "insert" : "update",
            s.WriteColumns.Select(c => new RestoreChangeDto(c, s.Current?[c]?.DeepClone(), s.Target[c]?.DeepClone())).ToList(),
            s.NotRestored, s.Warnings)).ToList(),
        Conflicts);
}

/// <summary>
/// Lập kế hoạch khôi phục một dòng nhật ký (UC-ADM-04, BR-ADM-06): đưa bản ghi về dữ liệu trước thay đổi (old_data),
/// phát hiện năm loại xung đột và áp các lựa chọn Admin đã gửi. Chạy lại được bao nhiêu lần cũng không ghi gì;
/// RestoreService gọi lại bên trong transaction trước khi ghi.
/// Thứ tự kiểm tra: cấu trúc → sửa tiếp → nghiệp vụ → trùng giá trị duy nhất → dữ liệu cha.
/// </summary>
public sealed class RestorePlanner(IAuditLogRepository logs, RestoreRules rules)
{
    private const int MaxParentDepth = 5;

    internal async Task<RestorePlan> BuildAsync(
        AuditLogRow log, IReadOnlyList<RestoreResolution> resolutions, bool forUpdate, CancellationToken ct)
    {
        if (RestoreCatalog.WhyNotRestorable(log.TableName, log.Action, log.OldData is not null) is { } why)
        {
            throw new AppException("ADM_NOT_RESTORABLE", why);
        }

        var plan = new RestorePlan(log.Id);
        var context = new BuildContext(plan, resolutions.ToDictionary(r => r.ConflictId), forUpdate, []);
        await AddStepAsync(context, log, 0, ct);
        return plan;
    }

    private sealed record BuildContext(
        RestorePlan Plan, Dictionary<string, RestoreResolution> Resolutions, bool ForUpdate, Dictionary<string, TableSchema> Schemas);

    private async Task<TableSchema> SchemaAsync(BuildContext ctx, string table, CancellationToken ct)
    {
        if (!ctx.Schemas.TryGetValue(table, out var schema))
        {
            schema = await logs.GetSchemaAsync(table, ct)
                ?? throw new AppException("ADM_TABLE_MISSING", $"Bảng {table} không còn tồn tại.");
            ctx.Schemas[table] = schema;
        }

        return schema;
    }

    private async Task AddStepAsync(BuildContext ctx, AuditLogRow log, int depth, CancellationToken ct)
    {
        var table = RestoreCatalog.Find(log.TableName)!;
        var schema = await SchemaAsync(ctx, log.TableName, ct);
        var recordId = log.RecordId ?? throw new AppException("ADM_NOT_RESTORABLE", "Dòng nhật ký không có khóa bản ghi.");
        var old = JsonNode.Parse(log.OldData!)!.AsObject();

        var keyJson = new JsonObject(schema.PrimaryKey.Select(k =>
            KeyValuePair.Create(k, old[k]?.DeepClone()))).ToJsonString();
        var currentText = await logs.GetRowAsync(schema, keyJson, ctx.ForUpdate, ct);
        var current = currentText is null ? null : JsonNode.Parse(currentText)!.AsObject();
        ctx.Plan.Watermarks[$"{schema.Table}/{recordId}"] = await logs.MaxLogIdAsync(schema.Table, recordId, ct);

        var insert = current is null;
        var step = new PlanStep
        {
            Schema = schema, RecordId = recordId, SourceLogId = log.Id, Insert = insert,
            Target = new JsonObject(), Current = current,
        };

        if (insert && !table.AllowInsert)
        {
            AddConflict(ctx, ConflictKinds.Business, schema.Table, recordId, null, "insert_not_allowed",
                "Bảng này có cột không khôi phục được nên không thêm lại dòng đã xóa hẳn (BR-ADM-16).", [], null, null);
        }

        // ---- 1. Đổi cấu trúc ----
        foreach (var key in old.Select(p => p.Key).Where(k => schema.Column(k) is null))
        {
            step.Warnings.Add($"Cột {key} không còn trong bảng; bỏ qua.");
        }

        foreach (var column in schema.Columns)
        {
            var name = column.Name;
            if (insert)
            {
                if (old.ContainsKey(name))
                {
                    step.Target[name] = old[name]?.DeepClone();
                }
                else if (column.Nullable || column.HasDefault)
                {
                    step.Warnings.Add($"Cột mới {name}: dùng giá trị mặc định.");
                }
                else
                {
                    var id = ConflictId(ConflictKinds.Schema, schema.Table, recordId, name);
                    if (ResolvedValue(ctx, id) is { } v)
                    {
                        step.Target[name] = v;
                    }

                    AddConflict(ctx, ConflictKinds.Schema, schema.Table, recordId, name, name,
                        $"Cột mới {name} bắt buộc có giá trị mà nhật ký không có.", [ConflictChoices.SetValue], null, null);
                }

                continue;
            }

            // Sửa dòng hiện có: cột không khôi phục và cột mới giữ giá trị hiện tại.
            step.Target[name] = current![name]?.DeepClone();
            if (name == RestoreCatalog.UpdatedAt || !old.ContainsKey(name))
            {
                if (!old.ContainsKey(name) && name != RestoreCatalog.UpdatedAt)
                {
                    step.Warnings.Add($"Cột mới {name}: giữ giá trị hiện tại.");
                }

                continue;
            }

            if (table.Excluded.Contains(name))
            {
                if (!JsonNode.DeepEquals(old[name], current[name]))
                {
                    step.NotRestored.Add(name);
                }

                continue;
            }

            step.Target[name] = old[name]?.DeepClone();
        }

        // Giá trị phải còn hợp lệ với kiểu cột và danh sách enum hiện tại.
        foreach (var name in step.WriteColumns)
        {
            var id = ConflictId(ConflictKinds.Schema, schema.Table, recordId, name);
            if (ResolvedValue(ctx, id) is { } replaced)
            {
                step.Target[name] = replaced;
            }

            if (await InvalidValueReasonAsync(schema, name, step.Target[name], ct) is { } reason)
            {
                AddConflict(ctx, ConflictKinds.Schema, schema.Table, recordId, name, name, reason,
                    [ConflictChoices.SetValue], current?[name], step.Target[name]);
            }
            else if (ctx.Resolutions.ContainsKey(id))
            {
                // Admin đã đặt giá trị cho cột này ở lần xem trước: vẫn hiện để biết giá trị đang dùng.
                AddConflict(ctx, ConflictKinds.Schema, schema.Table, recordId, name, name,
                    "Giá trị Admin đặt thay cho giá trị trong nhật ký.", [ConflictChoices.SetValue], current?[name], step.Target[name]);
            }
        }

        // ---- 2. Đã bị sửa tiếp ----
        if (!insert)
        {
            var later = await logs.GetLaterAsync(schema.Table, recordId, log.Id, ct);
            foreach (var name in step.WriteColumns.ToList())
            {
                var touching = later.Where(l => Touches(l, name)).Select(l => l.Id).ToList();
                if (touching.Count == 0)
                {
                    continue;
                }

                var id = AddConflict(ctx, ConflictKinds.ModifiedLater, schema.Table, recordId, name, name,
                    $"Cột {name} đã bị sửa tiếp sau thay đổi này.",
                    [ConflictChoices.Restore, ConflictChoices.Keep], current![name], step.Target[name], touching);
                if (Choice(ctx, id) == ConflictChoices.Keep)
                {
                    step.Target[name] = current[name]?.DeepClone();
                }
            }
        }

        // ---- 3. Mâu thuẫn nghiệp vụ ----
        foreach (var issue in await rules.CheckAsync(new RestoreRowContext(schema.Table, step.Target, current), ct))
        {
            var options = issue.FixColumn is null ? Array.Empty<string>() : [ConflictChoices.SetValue];
            var id = ConflictId(ConflictKinds.Business, schema.Table, recordId, issue.Code);
            if (issue.FixColumn is { } fix && ResolvedValue(ctx, id) is { } value)
            {
                step.Target[fix] = value;
                var stillWrong = (await rules.CheckAsync(new RestoreRowContext(schema.Table, step.Target, current), ct))
                    .Any(i => i.Code == issue.Code);
                AddConflict(ctx, ConflictKinds.Business, schema.Table, recordId, fix, issue.Code,
                    stillWrong ? issue.Message + " Giá trị Admin đặt vẫn chưa hợp lệ." : issue.Message, options,
                    current?[fix], step.Target[fix], resolvedOverride: stillWrong ? false : null);
                continue;
            }

            AddConflict(ctx, ConflictKinds.Business, schema.Table, recordId, issue.FixColumn, issue.Code, issue.Message, options,
                issue.FixColumn is null ? null : current?[issue.FixColumn], issue.FixColumn is null ? null : step.Target[issue.FixColumn]);
        }

        // ---- 4. Trùng giá trị duy nhất ----
        var writes = step.WriteColumns;
        foreach (var index in schema.UniqueIndexes)
        {
            if ((!insert && !index.Columns.Any(writes.Contains)) || index.Columns.Any(c => step.Target[c] is null))
            {
                continue;
            }

            var id = ConflictId(ConflictKinds.Unique, schema.Table, recordId, index.Name);
            if (ctx.Resolutions.TryGetValue(id, out var res))
            {
                if (res.Choice == ConflictChoices.Keep && !insert)
                {
                    foreach (var c in index.Columns)
                    {
                        step.Target[c] = current![c]?.DeepClone();
                    }
                }
                else if (res.Choice == ConflictChoices.SetValue && res.Value is { ValueKind: JsonValueKind.Object } obj)
                {
                    foreach (var p in obj.EnumerateObject().Where(p => index.Columns.Contains(p.Name)))
                    {
                        step.Target[p.Name] = JsonNode.Parse(p.Value.GetRawText());
                    }
                }
            }

            var clash = await logs.HasUniqueClashAsync(schema, index, step.Target.ToJsonString(), ct);
            if (clash || ctx.Resolutions.ContainsKey(id))
            {
                AddConflict(ctx, ConflictKinds.Unique, schema.Table, recordId, string.Join(",", index.Columns), index.Name,
                    clash
                        ? $"Trùng giá trị duy nhất ({string.Join(", ", index.Columns)}) với dòng khác."
                        : $"Đã đổi giá trị để không trùng ({string.Join(", ", index.Columns)}).",
                    insert ? [ConflictChoices.SetValue] : [ConflictChoices.SetValue, ConflictChoices.Keep],
                    current is null ? null : Pick(current, index.Columns), Pick(step.Target, index.Columns),
                    resolvedOverride: clash ? false : null);
            }
        }

        // ---- 5. Thiếu dữ liệu cha ----
        foreach (var fk in schema.ForeignKeys)
        {
            if (fk.Columns.Any(c => step.Target[c] is null))
            {
                continue;
            }

            var refSchema = await SchemaAsync(ctx, fk.RefTable, ct);
            var state = await logs.GetParentStateAsync(schema, fk, refSchema, step.Target.ToJsonString(), ct);
            if (state == ParentState.Ok)
            {
                continue;
            }

            var parentRecord = fk.RefColumns.Count == 1
                ? JsonString(step.Target[fk.Columns[0]])
                : new JsonObject(fk.Columns.Zip(fk.RefColumns, (c, rc) => KeyValuePair.Create(rc, step.Target[c]?.DeepClone())))
                    .ToJsonString();
            var options = new List<string>();
            AuditLogRow? parentLog = null;
            if (RestoreCatalog.Find(fk.RefTable) is { } parentTable && depth < MaxParentDepth)
            {
                parentLog = await logs.FindLatestRemovalAsync(fk.RefTable, parentRecord, ct);
                // Xóa mềm mà cột deleted_at không khôi phục được (ví dụ tài khoản đã xóa) thì không khôi phục cha.
                if (parentLog is not null && (parentLog.Action == "delete" || !parentTable.Excluded.Contains("deleted_at")))
                {
                    options.Add(ConflictChoices.RestoreParent);
                }
            }

            if (fk.Columns.All(c => schema.Column(c)!.Nullable))
            {
                options.Add(ConflictChoices.SetNull);
            }

            var id = AddConflict(ctx, ConflictKinds.ParentMissing, schema.Table, recordId, string.Join(",", fk.Columns), fk.Name,
                state == ParentState.Missing
                    ? $"Dòng cha {fk.RefTable} {parentRecord} đã bị xóa hẳn."
                    : $"Dòng cha {fk.RefTable} {parentRecord} đã bị xóa mềm.",
                options, null, new JsonObject { ["table"] = fk.RefTable, ["recordId"] = parentRecord, ["logId"] = parentLog?.Id });
            switch (Choice(ctx, id))
            {
                case ConflictChoices.RestoreParent when !ctx.Plan.Has(fk.RefTable, parentRecord):
                    await AddStepAsync(ctx, parentLog!, depth + 1, ct);
                    break;
                case ConflictChoices.SetNull:
                    foreach (var c in fk.Columns)
                    {
                        step.Target[c] = null;
                    }

                    break;
            }
        }

        ctx.Plan.Steps.Add(step);
    }

    /// <summary>Dòng nhật ký có đổi cột này không: thêm, xóa đổi mọi cột; sửa thì so trước và sau.</summary>
    public static bool Touches(AuditLogRow log, string column)
    {
        if (log.OldData is null || log.NewData is null)
        {
            return true;
        }

        var before = JsonNode.Parse(log.OldData)!.AsObject();
        var after = JsonNode.Parse(log.NewData)!.AsObject();
        return !JsonNode.DeepEquals(before[column], after[column]);
    }

    private async Task<string?> InvalidValueReasonAsync(TableSchema schema, string column, JsonNode? value, CancellationToken ct)
    {
        var info = schema.Column(column)!;
        if (value is null)
        {
            return info.Nullable ? null : $"Cột {column} không được trống.";
        }

        if (logs.GetEnumValues(schema.Table, column) is { } allowed
            && (value is not JsonValue v || !v.TryGetValue<string>(out var s) || !allowed.Contains(s)))
        {
            return $"Giá trị {value.ToJsonString()} của cột {column} không còn hợp lệ (cho phép: {string.Join(", ", allowed)}).";
        }

        // Kiểu json, jsonb và mảng do jsonb_populate_record tự đổi; chỉ kiểm tra giá trị đơn.
        if (info.DataType is "json" or "jsonb" || value is not JsonValue scalar)
        {
            return null;
        }

        var text = scalar.TryGetValue<string>(out var str) ? str : scalar.ToJsonString();
        return await logs.IsValidInputAsync(text, info.DataType, ct)
            ? null
            : $"Giá trị {value.ToJsonString()} không đổi được sang kiểu {info.DataType} của cột {column}.";
    }

    private static string ConflictId(string kind, string table, string recordId, string detail) =>
        $"{kind}:{table}:{recordId}:{detail}";

    /// <summary>Thêm xung đột; trả về id. Lựa chọn hợp lệ của Admin (nếu có) ghi vào Resolution.</summary>
    /// <param name="resolvedOverride">false: coi như chưa xử lý dù có lựa chọn (giá trị Admin đặt vẫn chưa ổn).</param>
    private static string AddConflict(
        BuildContext ctx, string kind, string table, string recordId, string? column, string detail, string message,
        IReadOnlyList<string> options, JsonNode? current, JsonNode? target, IReadOnlyList<long>? laterLogIds = null,
        bool? resolvedOverride = null)
    {
        var id = ConflictId(kind, table, recordId, detail);
        if (ctx.Plan.Conflicts.Any(c => c.Id == id))
        {
            ctx.Plan.Conflicts.RemoveAll(c => c.Id == id);
        }

        var choice = ctx.Resolutions.TryGetValue(id, out var r) && options.Contains(r.Choice)
            && (r.Choice != ConflictChoices.SetValue || r.Value is not null) ? r.Choice : null;
        if (resolvedOverride == false)
        {
            choice = null;
        }

        ctx.Plan.Conflicts.Add(new RestoreConflictDto(
            id, kind, table, recordId, column, message, options, current?.DeepClone(), target?.DeepClone(), laterLogIds, choice));
        return id;
    }

    private static string? Choice(BuildContext ctx, string id) =>
        ctx.Plan.Conflicts.FirstOrDefault(c => c.Id == id)?.Resolution;

    private static JsonNode? ResolvedValue(BuildContext ctx, string id) =>
        ctx.Resolutions.TryGetValue(id, out var r) && r.Choice == ConflictChoices.SetValue && r.Value is { } v
            ? JsonNode.Parse(v.GetRawText())
            : null;

    private static JsonObject Pick(JsonObject row, IEnumerable<string> columns) =>
        new(columns.Select(c => KeyValuePair.Create(c, row[c]?.DeepClone())));

    private static string JsonString(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) ? s : node?.ToJsonString() ?? string.Empty;
}
