using System.Data.Common;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Một dòng audit_logs (db/sql/001_audit_logs.sql). Dữ liệu trước, sau là JSON thô.</summary>
public sealed record AuditLogRow(
    long Id,
    string TableName,
    string? RecordId,
    string Action,
    string? OldData,
    string? NewData,
    string ActorType,
    Guid? ActorId,
    long? RestoredFromLogId,
    string? Reason,
    DateTime CreatedAt);

public sealed record AuditLogFilter(
    string? TableName,
    string? RecordId,
    string? ActorType,
    Guid? ActorId,
    string? Action,
    DateTime? From,
    DateTime? To);

/// <param name="DataType">Kiểu theo format_type, ví dụ "uuid", "character varying(200)", "timestamp with time zone".</param>
/// <param name="HasDefault">Có giá trị mặc định, hoặc là cột identity.</param>
public sealed record ColumnInfo(string Name, string DataType, bool Nullable, bool HasDefault, bool IsIdentity);

/// <param name="Predicate">Điều kiện của chỉ mục có điều kiện (ví dụ "status &lt;&gt; 'rejected'"), null khi không có.</param>
public sealed record UniqueIndexInfo(string Name, IReadOnlyList<string> Columns, string? Predicate);

public sealed record ForeignKeyInfo(string Name, IReadOnlyList<string> Columns, string RefTable, IReadOnlyList<string> RefColumns);

/// <summary>Cấu trúc hiện tại của một bảng, đọc từ catalog của PostgreSQL.</summary>
public sealed record TableSchema(
    string Table,
    IReadOnlyList<ColumnInfo> Columns,
    IReadOnlyList<string> PrimaryKey,
    IReadOnlyList<UniqueIndexInfo> UniqueIndexes,
    IReadOnlyList<ForeignKeyInfo> ForeignKeys)
{
    public ColumnInfo? Column(string name) => Columns.FirstOrDefault(c => c.Name == name);

    public bool HasSoftDelete => Column("deleted_at") is not null;
}

public enum ParentState
{
    Ok,
    Missing,
    SoftDeleted,
}

/// <summary>
/// Đọc nhật ký (UC-ADM-03) và các thao tác mức thấp cho khôi phục (UC-ADM-04): cấu trúc bảng, dòng hiện tại, kiểm tra
/// trùng giá trị duy nhất, dữ liệu cha, ghi lại dòng. Mọi tên bảng, tên cột đưa vào câu lệnh đều lấy từ catalog
/// và được đặt trong dấu nháy kép; giá trị luôn đi qua tham số. Dòng mục tiêu dựng bằng jsonb_populate_record.
/// Quy tắc nghiệp vụ (bảng nào khôi phục được, xung đột nào) nằm ở lớp Business.
/// </summary>
public interface IAuditLogRepository
{
    /// <summary>Mới nhất trước; <paramref name="beforeId"/> là con trỏ (id của dòng cuối trang trước).</summary>
    Task<IReadOnlyList<AuditLogRow>> ListAsync(AuditLogFilter filter, long? beforeId, int take, CancellationToken ct);

    Task<AuditLogRow?> GetAsync(long id, CancellationToken ct);

    /// <summary>Nhật ký của cùng bản ghi, sau dòng <paramref name="afterId"/>, cũ nhất trước.</summary>
    Task<IReadOnlyList<AuditLogRow>> GetLaterAsync(string table, string recordId, long afterId, CancellationToken ct);

    /// <summary>Id nhật ký lớn nhất của bản ghi; 0 khi chưa có.</summary>
    Task<long> MaxLogIdAsync(string table, string recordId, CancellationToken ct);

    /// <summary>Dòng nhật ký gần nhất đã xóa bản ghi: xóa hẳn (delete), hoặc xóa mềm (deleted_at từ trống thành có giá trị).</summary>
    Task<AuditLogRow?> FindLatestRemovalAsync(string table, string recordId, CancellationToken ct);

    /// <summary>Dòng nhật ký mới nhất của từng bản ghi trong <paramref name="table"/> (dùng cho bảng nhỏ như system_settings).</summary>
    Task<IReadOnlyList<AuditLogRow>> ListLatestPerRecordAsync(string table, CancellationToken ct);

    /// <summary>Các bảng đang bật ghi nhật ký (có trigger audit_*).</summary>
    Task<IReadOnlyList<string>> ListAuditedTablesAsync(CancellationToken ct);

    /// <summary>Null khi bảng không tồn tại.</summary>
    Task<TableSchema?> GetSchemaAsync(string table, CancellationToken ct);

    /// <summary>Giá trị hợp lệ của cột enum (lưu dạng chuỗi snake_case, theo mô hình EF); null khi cột không phải enum.</summary>
    IReadOnlyList<string>? GetEnumValues(string table, string column);

    /// <summary>Dòng hiện tại (kể cả đã xóa mềm) dạng JSON, theo các cột khóa trong <paramref name="keyJson"/>.</summary>
    /// <param name="forUpdate">Khóa dòng (SELECT … FOR UPDATE) khi đọc trong transaction khôi phục.</param>
    Task<string?> GetRowAsync(TableSchema schema, string keyJson, bool forUpdate, CancellationToken ct);

    /// <summary>Chuỗi có đổi được sang kiểu của cột không (pg_input_is_valid).</summary>
    Task<bool> IsValidInputAsync(string text, string dataType, CancellationToken ct);

    /// <summary>
    /// Dòng mục tiêu có trùng chỉ mục duy nhất với dòng khác không (đã xét điều kiện của chỉ mục cho cả hai dòng).
    /// </summary>
    Task<bool> HasUniqueClashAsync(TableSchema schema, UniqueIndexInfo index, string targetJson, CancellationToken ct);

    Task<ParentState> GetParentStateAsync(
        TableSchema schema, ForeignKeyInfo fk, TableSchema refSchema, string targetJson, CancellationToken ct);

    /// <summary>
    /// Bên trong transaction đang chạy: đánh dấu các thay đổi tiếp theo là khôi phục từ dòng nhật ký này;
    /// trigger ghi action = restore và restored_from_log_id.
    /// </summary>
    Task MarkRestoreAsync(long sourceLogId, CancellationToken ct);

    /// <summary>Ghi các cột cho trong <paramref name="targetJson"/> vào dòng hiện có; updated_at (nếu có) là now().</summary>
    Task<int> UpdateRowAsync(TableSchema schema, IReadOnlyCollection<string> columns, string targetJson, CancellationToken ct);

    /// <summary>Thêm lại dòng đã xóa hẳn với các cột cho trong <paramref name="targetJson"/>; cột khác lấy mặc định.</summary>
    Task<int> InsertRowAsync(TableSchema schema, IReadOnlyCollection<string> columns, string targetJson, CancellationToken ct);
}

public sealed class AuditLogRepository(AppDbContext db) : IAuditLogRepository
{
    private const string Columns =
        "id, table_name, record_id, action, old_data::text, new_data::text, actor_type, actor_id, restored_from_log_id, reason, created_at";

    public async Task<IReadOnlyList<AuditLogRow>> ListAsync(
        AuditLogFilter filter, long? beforeId, int take, CancellationToken ct)
    {
        var where = new List<string>();
        var args = new List<NpgsqlParameter>();
        void Add(string condition, string name, object value, NpgsqlDbType type)
        {
            where.Add(condition);
            args.Add(new NpgsqlParameter(name, type) { Value = value });
        }

        if (filter.TableName is { } t) Add("table_name = @table", "table", t, NpgsqlDbType.Text);
        if (filter.RecordId is { } r) Add("record_id = @record", "record", r, NpgsqlDbType.Text);
        if (filter.ActorType is { } at) Add("actor_type = @actor_type", "actor_type", at, NpgsqlDbType.Text);
        if (filter.ActorId is { } ai) Add("actor_id = @actor_id", "actor_id", ai, NpgsqlDbType.Uuid);
        if (filter.Action is { } ac) Add("action = @action", "action", ac, NpgsqlDbType.Text);
        if (filter.From is { } f) Add("created_at >= @from", "from", f, NpgsqlDbType.TimestampTz);
        if (filter.To is { } to) Add("created_at < @to", "to", to, NpgsqlDbType.TimestampTz);
        if (beforeId is { } b) Add("id < @before", "before", b, NpgsqlDbType.Bigint);
        args.Add(new NpgsqlParameter("take", NpgsqlDbType.Integer) { Value = take });

        var sql = $"SELECT {Columns} FROM audit_logs"
            + (where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : string.Empty)
            + " ORDER BY id DESC LIMIT @take";
        return await QueryLogsAsync(sql, args, ct);
    }

    public async Task<AuditLogRow?> GetAsync(long id, CancellationToken ct) =>
        (await QueryLogsAsync($"SELECT {Columns} FROM audit_logs WHERE id = @id",
            [new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = id }], ct)).FirstOrDefault();

    public Task<IReadOnlyList<AuditLogRow>> GetLaterAsync(string table, string recordId, long afterId, CancellationToken ct) =>
        QueryLogsAsync(
            $"SELECT {Columns} FROM audit_logs WHERE table_name = @t AND record_id = @r AND id > @after ORDER BY id",
            [Text("t", table), Text("r", recordId), new NpgsqlParameter("after", NpgsqlDbType.Bigint) { Value = afterId }], ct);

    public async Task<long> MaxLogIdAsync(string table, string recordId, CancellationToken ct) =>
        await ScalarAsync<long?>(
            "SELECT max(id) FROM audit_logs WHERE table_name = @t AND record_id = @r",
            [Text("t", table), Text("r", recordId)], ct) ?? 0;

    public Task<IReadOnlyList<AuditLogRow>> ListLatestPerRecordAsync(string table, CancellationToken ct) =>
        QueryLogsAsync(
            $"SELECT DISTINCT ON (record_id) {Columns} FROM audit_logs WHERE table_name = @t ORDER BY record_id, id DESC",
            [Text("t", table)], ct);

    public async Task<AuditLogRow?> FindLatestRemovalAsync(string table, string recordId, CancellationToken ct) =>
        (await QueryLogsAsync(
            $"SELECT {Columns} FROM audit_logs WHERE table_name = @t AND record_id = @r AND old_data IS NOT NULL AND ("
            + "action = 'delete' OR (old_data ->> 'deleted_at' IS NULL AND new_data ->> 'deleted_at' IS NOT NULL)) "
            + "ORDER BY id DESC LIMIT 1",
            [Text("t", table), Text("r", recordId)], ct)).FirstOrDefault();

    public async Task<IReadOnlyList<string>> ListAuditedTablesAsync(CancellationToken ct)
    {
        var rows = new List<string>();
        await using var cmd = await CommandAsync(
            "SELECT DISTINCT c.relname FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid "
            + "JOIN pg_namespace n ON n.oid = c.relnamespace "
            + "WHERE NOT t.tgisinternal AND t.tgname LIKE 'audit\\_%' AND n.nspname = current_schema() ORDER BY 1", [], ct);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    public async Task<TableSchema?> GetSchemaAsync(string table, CancellationToken ct)
    {
        var columns = new List<ColumnInfo>();
        await using (var cmd = await CommandAsync(
            "SELECT a.attname, format_type(a.atttypid, a.atttypmod), NOT a.attnotnull, "
            + "a.atthasdef OR a.attidentity <> '', a.attidentity <> '' "
            + "FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace "
            + "WHERE c.relname = @t AND n.nspname = current_schema() AND a.attnum > 0 AND NOT a.attisdropped "
            + "AND a.attgenerated = '' ORDER BY a.attnum",
            [Text("t", table)], ct))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                columns.Add(new ColumnInfo(
                    reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetBoolean(4)));
            }
        }

        if (columns.Count == 0)
        {
            return null;
        }

        var primaryKey = new List<string>();
        var uniques = new List<UniqueIndexInfo>();
        await using (var cmd = await CommandAsync(
            "SELECT i.relname, ix.indisprimary, pg_get_expr(ix.indpred, ix.indrelid), "
            + "array(SELECT a.attname FROM unnest(ix.indkey::int2[]) WITH ORDINALITY k(attnum, ord) "
            + "JOIN pg_attribute a ON a.attrelid = ix.indrelid AND a.attnum = k.attnum ORDER BY k.ord), "
            + "0 = ANY (ix.indkey::int2[]) "
            + "FROM pg_index ix JOIN pg_class c ON c.oid = ix.indrelid JOIN pg_class i ON i.oid = ix.indexrelid "
            + "JOIN pg_namespace n ON n.oid = c.relnamespace "
            + "WHERE c.relname = @t AND n.nspname = current_schema() AND ix.indisunique ORDER BY i.relname",
            [Text("t", table)], ct))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                var cols = reader.GetFieldValue<string[]>(3);
                if (reader.GetBoolean(1))
                {
                    primaryKey.AddRange(cols);
                }
                else if (!reader.GetBoolean(4))
                {
                    // Chỉ mục trên biểu thức (indkey có 0) không xét; các bảng khôi phục được không có loại này.
                    uniques.Add(new UniqueIndexInfo(reader.GetString(0), cols, reader.IsDBNull(2) ? null : reader.GetString(2)));
                }
            }
        }

        var fks = new List<ForeignKeyInfo>();
        await using (var cmd = await CommandAsync(
            "SELECT con.conname, rc.relname, "
            + "array(SELECT a.attname FROM unnest(con.conkey) WITH ORDINALITY k(attnum, ord) "
            + "JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum ORDER BY k.ord), "
            + "array(SELECT a.attname FROM unnest(con.confkey) WITH ORDINALITY k(attnum, ord) "
            + "JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = k.attnum ORDER BY k.ord) "
            + "FROM pg_constraint con JOIN pg_class c ON c.oid = con.conrelid JOIN pg_class rc ON rc.oid = con.confrelid "
            + "JOIN pg_namespace n ON n.oid = c.relnamespace "
            + "WHERE con.contype = 'f' AND c.relname = @t AND n.nspname = current_schema() ORDER BY con.conname",
            [Text("t", table)], ct))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                fks.Add(new ForeignKeyInfo(
                    reader.GetString(0), reader.GetFieldValue<string[]>(2), reader.GetString(1), reader.GetFieldValue<string[]>(3)));
            }
        }

        return new TableSchema(table, columns, primaryKey, uniques, fks);
    }

    public IReadOnlyList<string>? GetEnumValues(string table, string column)
    {
        var entity = db.Model.GetEntityTypes().FirstOrDefault(e => e.GetTableName() == table);
        var property = entity?.GetProperties().FirstOrDefault(p => p.GetColumnName() == column);
        var type = property is null ? null : Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        return type is { IsEnum: true } ? Enum.GetNames(type).Select(Naming.ToSnakeCase).ToList() : null;
    }

    public async Task<string?> GetRowAsync(TableSchema schema, string keyJson, bool forUpdate, CancellationToken ct) =>
        await ScalarAsync<string?>(
            $"SELECT to_jsonb(t)::text FROM {Q(schema.Table)} t, jsonb_populate_record(NULL::{Q(schema.Table)}, @key) n "
            + $"WHERE {KeyMatch(schema, "t", "n")}" + (forUpdate ? " FOR UPDATE OF t" : string.Empty),
            [Json("key", keyJson)], ct);

    public async Task<bool> IsValidInputAsync(string text, string dataType, CancellationToken ct) =>
        await ScalarAsync<bool?>("SELECT pg_input_is_valid(@v, @type)", [Text("v", text), Text("type", dataType)], ct) ?? false;

    public async Task<bool> HasUniqueClashAsync(
        TableSchema schema, UniqueIndexInfo index, string targetJson, CancellationToken ct)
    {
        var t = Q(schema.Table);
        var same = string.Join(" AND ", index.Columns.Select(c => $"x.{Q(c)} = n.{Q(c)}"));
        // Trong truy vấn con, cột không ghi bảng trong điều kiện của chỉ mục thuộc về x (bảng gần nhất);
        // ở ngoài, cột không ghi bảng thuộc về n (dòng mục tiêu).
        var predicate = index.Predicate is null ? "TRUE" : $"({index.Predicate})";
        var sql = $"SELECT {predicate} AND EXISTS (SELECT 1 FROM {t} x WHERE {same} AND {predicate} "
            + $"AND NOT ({KeyMatch(schema, "x", "n")})) FROM jsonb_populate_record(NULL::{t}, @target) n";
        return await ScalarAsync<bool?>(sql, [Json("target", targetJson)], ct) ?? false;
    }

    public async Task<ParentState> GetParentStateAsync(
        TableSchema schema, ForeignKeyInfo fk, TableSchema refSchema, string targetJson, CancellationToken ct)
    {
        var match = string.Join(" AND ", fk.Columns.Zip(fk.RefColumns, (c, rc) => $"r.{Q(rc)} = n.{Q(c)}"));
        var softDeleted = refSchema.HasSoftDelete
            ? $"WHEN EXISTS (SELECT 1 FROM {Q(refSchema.Table)} r WHERE {match} AND r.deleted_at IS NOT NULL) THEN 'deleted' "
            : string.Empty;
        var sql = $"SELECT CASE WHEN NOT EXISTS (SELECT 1 FROM {Q(refSchema.Table)} r WHERE {match}) THEN 'missing' "
            + softDeleted + $"ELSE 'ok' END FROM jsonb_populate_record(NULL::{Q(schema.Table)}, @target) n";
        return await ScalarAsync<string?>(sql, [Json("target", targetJson)], ct) switch
        {
            "missing" => ParentState.Missing,
            "deleted" => ParentState.SoftDeleted,
            _ => ParentState.Ok,
        };
    }

    public async Task MarkRestoreAsync(long sourceLogId, CancellationToken ct)
    {
        RequireTransaction();
        await ScalarAsync<string?>(
            "SELECT set_config('lovespot.restored_from_log_id', @id, true)", [Text("id", sourceLogId.ToString())], ct);
    }

    public async Task<int> UpdateRowAsync(
        TableSchema schema, IReadOnlyCollection<string> columns, string targetJson, CancellationToken ct)
    {
        RequireTransaction();
        var sets = columns.Select(c => $"{Q(c)} = n.{Q(c)}").ToList();
        if (schema.Column("updated_at") is not null && !columns.Contains("updated_at"))
        {
            sets.Add("updated_at = now()");
        }

        var t = Q(schema.Table);
        var sql = $"UPDATE {t} t SET {string.Join(", ", sets)} FROM jsonb_populate_record(NULL::{t}, @target) n "
            + $"WHERE {KeyMatch(schema, "t", "n")}";
        return await ExecuteAsync(sql, [Json("target", targetJson)], ct);
    }

    public async Task<int> InsertRowAsync(
        TableSchema schema, IReadOnlyCollection<string> columns, string targetJson, CancellationToken ct)
    {
        RequireTransaction();
        var cols = string.Join(", ", columns.Select(Q));
        var overriding = schema.Columns.Any(c => c.IsIdentity && columns.Contains(c.Name)) ? " OVERRIDING SYSTEM VALUE" : string.Empty;
        var t = Q(schema.Table);
        var sql = $"INSERT INTO {t} ({cols}){overriding} SELECT {cols} FROM jsonb_populate_record(NULL::{t}, @target)";
        return await ExecuteAsync(sql, [Json("target", targetJson)], ct);
    }

    // ---------- Hỗ trợ ----------

    /// <summary>Tên định danh trong dấu nháy kép (tên lấy từ catalog, vẫn thoát dấu nháy cho chắc).</summary>
    private static string Q(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static string KeyMatch(TableSchema schema, string left, string right) =>
        string.Join(" AND ", schema.PrimaryKey.Select(c => $"{left}.{Q(c)} = {right}.{Q(c)}"));

    private static NpgsqlParameter Text(string name, string value) => new(name, NpgsqlDbType.Text) { Value = value };

    private static NpgsqlParameter Json(string name, string value) => new(name, NpgsqlDbType.Jsonb) { Value = value };

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Ghi khi khôi phục phải nằm trong transaction.");
        }
    }

    private async Task<DbCommand> CommandAsync(string sql, IEnumerable<NpgsqlParameter> args, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await db.Database.OpenConnectionAsync(ct);
        }

        var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        foreach (var arg in args)
        {
            cmd.Parameters.Add(arg);
        }

        return cmd;
    }

    private async Task<T?> ScalarAsync<T>(string sql, IEnumerable<NpgsqlParameter> args, CancellationToken ct)
    {
        await using var cmd = await CommandAsync(sql, args, ct);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value is null or DBNull ? default : (T)value;
    }

    private async Task<int> ExecuteAsync(string sql, IEnumerable<NpgsqlParameter> args, CancellationToken ct)
    {
        await using var cmd = await CommandAsync(sql, args, ct);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<IReadOnlyList<AuditLogRow>> QueryLogsAsync(
        string sql, IEnumerable<NpgsqlParameter> args, CancellationToken ct)
    {
        var rows = new List<AuditLogRow>();
        await using var cmd = await CommandAsync(sql, args, ct);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new AuditLogRow(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetGuid(7),
                reader.IsDBNull(8) ? null : reader.GetInt64(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.GetDateTime(10)));
        }

        return rows;
    }
}
