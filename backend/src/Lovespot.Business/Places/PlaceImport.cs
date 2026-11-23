using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Places;

// Nạp địa điểm có sẵn từ CSV (BR-PLC-01, BR-PLC-17, BR-PLC-18). Định dạng: docs/places-import-format.md.

/// <summary>Một dòng CSV đã tách cột, kèm số dòng bắt đầu trong file (dòng tiêu đề là 1).</summary>
public sealed record CsvRecord(int Line, IReadOnlyList<string> Fields);

/// <summary>Đọc CSV theo RFC 4180: nháy kép bao giá trị, "" là một dấu nháy, giá trị trong nháy được xuống dòng.</summary>
public static class Csv
{
    public static IReadOnlyList<CsvRecord> Parse(string text)
    {
        var records = new List<CsvRecord>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var line = 1;
        var recordLine = 1;
        var i = text.Length > 0 && text[0] == '﻿' ? 1 : 0;

        void EndField()
        {
            fields.Add(field.ToString());
            field.Clear();
        }

        void EndRecord()
        {
            EndField();
            if (fields.Count > 1 || fields[0].Length > 0)
            {
                records.Add(new CsvRecord(recordLine, fields.ToList()));
            }

            fields.Clear();
        }

        for (; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    if (c == '\n') line++;
                    field.Append(c);
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else if (c == ',')
            {
                EndField();
            }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndRecord();
                line++;
                recordLine = line;
            }
            else
            {
                field.Append(c);
            }
        }

        if (quoted)
        {
            throw new FormatException($"Dòng {recordLine}: thiếu dấu nháy kép đóng.");
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            EndRecord();
        }

        return records;
    }
}

/// <summary>Một địa điểm hợp lệ đọc từ file.</summary>
public sealed record PlaceImportRow(
    int Line,
    string ExternalId,
    string Name,
    string Address,
    decimal Lat,
    decimal Lng,
    string Category,
    IReadOnlyList<string> Tags,
    int? PriceMin,
    int? PriceMax,
    string? OpenHours,
    string? Phone,
    IReadOnlyList<string> Images,
    string DataProvider);

public sealed record PlaceImportError(int Line, string? ExternalId, IReadOnlyList<string> Errors);

/// <summary>Kiểm tra từng dòng theo docs/places-import-format.md. BR-PLC-18: thiếu địa chỉ, tọa độ, danh mục thì bỏ dòng, không điền giá trị giả.</summary>
public static partial class PlaceImportParser
{
    public static readonly string[] Columns =
        ["external_id", "name", "address", "lat", "lng", "category", "tags", "price_min", "price_max", "open_hours", "phone", "images", "data_provider"];

    public static readonly string[] RequiredColumns = ["external_id", "name", "address", "lat", "lng", "category"];

    /// <summary>Đọc cả file: tách dòng hợp lệ và dòng lỗi. Ném <see cref="FormatException"/> khi thiếu cột hay sai cấu trúc CSV.</summary>
    public static (IReadOnlyList<PlaceImportRow> Rows, IReadOnlyList<PlaceImportError> Errors) Parse(string text)
    {
        var records = Csv.Parse(text);
        if (records.Count == 0)
        {
            throw new FormatException("File trống.");
        }

        var header = records[0].Fields.Select(h => h.Trim().ToLowerInvariant()).ToList();
        var missing = RequiredColumns.Where(c => !header.Contains(c)).ToList();
        if (missing.Count > 0)
        {
            throw new FormatException("Thiếu cột bắt buộc: " + string.Join(", ", missing) + ".");
        }

        var unknown = header.Where(h => !Columns.Contains(h)).ToList();
        if (unknown.Count > 0)
        {
            throw new FormatException("Cột không có trong định dạng: " + string.Join(", ", unknown) + ".");
        }

        var rows = new List<PlaceImportRow>();
        var errors = new List<PlaceImportError>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var record in records.Skip(1))
        {
            if (record.Fields.Count != header.Count)
            {
                errors.Add(new(record.Line, null, [$"Có {record.Fields.Count} cột, tiêu đề có {header.Count} cột."]));
                continue;
            }

            var get = (string column) => header.IndexOf(column) is var i and >= 0 ? record.Fields[i].Trim() : string.Empty;
            var (row, rowErrors) = ParseRow(record.Line, get);
            if (row is not null && seen.TryGetValue(row.ExternalId, out var firstLine))
            {
                rowErrors = [.. rowErrors, $"external_id trùng với dòng {firstLine}."];
                row = null;
            }

            if (row is null)
            {
                errors.Add(new(record.Line, NullIfEmpty(get("external_id")), rowErrors));
            }
            else
            {
                seen[row.ExternalId] = row.Line;
                rows.Add(row);
            }
        }

        return (rows, errors);
    }

    public static (PlaceImportRow? Row, IReadOnlyList<string> Errors) ParseRow(int line, Func<string, string> get)
    {
        var errors = new List<string>();

        string Required(string column, int max)
        {
            var v = get(column);
            if (v.Length == 0) errors.Add($"Thiếu {column}.");
            else if (v.Length > max) errors.Add($"{column} dài quá {max} ký tự.");
            return v;
        }

        decimal Coordinate(string column, decimal limit)
        {
            var v = get(column);
            if (v.Length == 0)
            {
                errors.Add($"Thiếu {column}.");
                return 0;
            }

            if (!decimal.TryParse(v, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)
                || d < -limit || d > limit || decimal.Round(d, 6) != d)
            {
                errors.Add($"{column} phải là số từ {-limit} đến {limit}, tối đa 6 chữ số thập phân.");
            }

            return d;
        }

        int? Price(string column)
        {
            var v = get(column);
            if (v.Length == 0) return null;
            if (int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return n;
            errors.Add($"{column} phải là số nguyên không âm.");
            return null;
        }

        IReadOnlyList<string> List(string column) =>
            get(column).Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        var externalId = Required("external_id", 100);
        var name = Required("name", 200);
        var address = Required("address", 500);
        var lat = Coordinate("lat", 90);
        var lng = Coordinate("lng", 180);
        var category = Required("category", 100);
        var priceMin = Price("price_min");
        var priceMax = Price("price_max");
        if (priceMin is { } min && priceMax is { } max && max < min)
        {
            errors.Add("price_max phải lớn hơn hoặc bằng price_min.");
        }

        var tags = List("tags").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (tags.Count > 20) errors.Add("Quá 20 tag.");
        if (tags.Any(t => t.Length > 100)) errors.Add("Tên tag dài quá 100 ký tự.");

        var images = List("images");
        if (images.Count > 10) errors.Add("Quá 10 ảnh.");
        if (images.Any(u => u.Length > 500 || !Uri.TryCreate(u, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https")))
        {
            errors.Add("Ảnh phải là URL http hoặc https, tối đa 500 ký tự.");
        }

        string? openHours = NullIfEmpty(get("open_hours"));
        if (openHours is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(openHours);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) errors.Add("open_hours phải là JSON object.");
                else openHours = doc.RootElement.GetRawText();
            }
            catch (JsonException)
            {
                errors.Add("open_hours không phải JSON hợp lệ.");
            }
        }

        var phone = NullIfEmpty(get("phone"));
        if (phone is { Length: > 20 }) errors.Add("phone dài quá 20 ký tự.");

        // Nguồn dữ liệu (data_provider, ERD bản 14; BR-PLC-22): lấy từ cột data_provider nếu có, không thì suy từ tiền tố external_id.
        // Tiền tố lạ thì báo lỗi dòng, không đoán.
        var dataProvider = get("data_provider").ToLowerInvariant();
        if (dataProvider.Length > 0)
        {
            if (!DataProviderPattern().IsMatch(dataProvider))
            {
                errors.Add($"data_provider chỉ gồm chữ thường a-z, số, dấu _, bắt đầu bằng chữ, tối đa {PlaceDataProviders.MaxLength} ký tự.");
            }
        }
        else if (externalId.Length > 0)
        {
            dataProvider = PlaceDataProviders.FromExternalId(externalId) ?? string.Empty;
            if (dataProvider.Length == 0)
            {
                errors.Add($"Không xác định được nguồn dữ liệu: external_id \"{externalId}\" không có tiền tố đã biết ("
                    + string.Join(", ", PlaceDataProviders.Prefixes.Select(x => x.Prefix)) + "); thêm cột data_provider.");
            }
        }

        return errors.Count > 0
            ? (null, errors)
            : (new PlaceImportRow(line, externalId, name, address, lat, lng, category, tags, priceMin, priceMax, openHours, phone, images, dataProvider), errors);
    }

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;

    [GeneratedRegex("^[a-z][a-z0-9_]{0,49}$")]
    private static partial Regex DataProviderPattern();
}

/// <param name="SkippedExisting">external_id đã có trong hệ thống (kể cả đã xóa mềm): bỏ qua, không sửa.</param>
/// <param name="DroppedTags">Khi nạp với ánh xạ <see cref="ScrapedPlaceMapping"/>: tag nguồn không nhập, kèm số lần gặp.</param>
public sealed record PlaceImportReport(
    bool DryRun,
    int TotalRows,
    int ValidRows,
    int PlacesCreated,
    int SkippedExisting,
    IReadOnlyList<string> CategoriesCreated,
    IReadOnlyList<string> TagsCreated,
    int ImagesCreated,
    IReadOnlyList<PlaceImportError> Errors,
    IReadOnlyDictionary<string, int>? DroppedTags = null);

public interface IPlaceImportService
{
    /// <param name="scrapedMapping">Áp dụng <see cref="ScrapedPlaceMapping"/> (file seed của AI_service) trước khi nạp.</param>
    Task<PlaceImportReport> ImportAsync(string csvText, bool dryRun, CancellationToken ct, bool scrapedMapping = false);
}

/// <summary>
/// BR-PLC-17: nạp địa điểm do đội vận hành chạy bằng script; chạy lại không tạo trùng theo external_id (BR-PLC-01); người thực
/// hiện trong nhật ký là import (BR-ADM-03). BR-PLC-18: chỉ nạp dòng đủ địa chỉ, tọa độ, danh mục. Địa điểm đã có thì bỏ qua để
/// không ghi đè thông tin Staff, Shop đã sửa (BR-PLC-15) hay trạng thái ẩn (BR-PLC-16). Cả lần nạp trong một transaction;
/// chạy thử thì làm y như thật rồi hủy transaction, nên thống kê đúng như lần chạy thật.
/// BR-PLC-23: dòng có nguồn dữ liệu không được phép ở môi trường này (<see cref="DataProviderPolicy"/>) bị bỏ, báo lỗi từng dòng.
/// Kiểm sau mọi bước đổi dữ liệu dòng (ánh xạ nguồn), ngay trước khi ghi.
/// </summary>
public sealed class PlaceImportService(
    IPlaceRepository places,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    IAuditActorScope auditActor,
    TimeProvider clock,
    DataProviderPolicy providers) : IPlaceImportService
{
    /// <summary>Hai lần nạp không chạy cùng lúc.</summary>
    public const long ImportLockKey = 7103;

    /// <summary>BR-PLC-23: tách dòng có nguồn không được phép thành dòng lỗi; danh sách lỗi xếp theo số dòng.</summary>
    public static (IReadOnlyList<PlaceImportRow> Rows, IReadOnlyList<PlaceImportError> Errors) ApplyProviderPolicy(
        IReadOnlyList<PlaceImportRow> rows, IReadOnlyList<PlaceImportError> errors, DataProviderPolicy policy)
    {
        var rejected = rows.Where(r => !policy.IsAllowed(r.DataProvider))
            .Select(r => new PlaceImportError(r.Line, r.ExternalId, [policy.RejectMessage(r.DataProvider)]))
            .ToList();
        if (rejected.Count == 0) return (rows, errors);
        return (rows.Where(r => policy.IsAllowed(r.DataProvider)).ToList(), errors.Concat(rejected).OrderBy(e => e.Line).ToList());
    }

    public async Task<PlaceImportReport> ImportAsync(string csvText, bool dryRun, CancellationToken ct, bool scrapedMapping = false)
    {
        var (parsed, parseErrors) = PlaceImportParser.Parse(csvText);
        var rows = parsed;
        var errors = parseErrors;
        Dictionary<string, int>? dropped = null;
        if (scrapedMapping)
        {
            (rows, errors, dropped) = ApplyMapping(parsed, parseErrors);
        }

        // BR-PLC-23: kiểm nguồn sau ánh xạ, ngay trước khi ghi.
        (rows, errors) = ApplyProviderPolicy(rows, errors, providers);

        auditActor.ActAsImport();
        PlaceImportReport? report = null;

        async Task Work(CancellationToken c)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var existing = await places.GetExistingExternalIdsAsync(rows.Select(r => r.ExternalId).ToList(), c);
            var toCreate = rows.Where(r => !existing.Contains(r.ExternalId)).ToList();

            // Danh mục, tag chưa có thì tạo trước để có id.
            var categories = (await places.GetCategoriesAsync(c)).ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
            var tags = (await places.GetPlaceTagCatalogAsync(c)).ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
            var newCategories = new List<string>();
            var newTags = new List<string>();
            foreach (var name in toCreate.Select(r => r.Category).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!categories.ContainsKey(name))
                {
                    var category = new Category { Name = name, CreatedAt = now };
                    places.AddCategory(category);
                    categories[name] = category;
                    newCategories.Add(name);
                }
            }

            foreach (var name in toCreate.SelectMany(r => r.Tags).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!tags.ContainsKey(name))
                {
                    var tag = new Tag { Name = name, Type = TagType.Place, CreatedAt = now };
                    places.AddTagToCatalog(tag);
                    tags[name] = tag;
                    newTags.Add(name);
                }
            }

            await unitOfWork.SaveChangesAsync(c);

            var images = 0;
            foreach (var row in toCreate)
            {
                var place = new Place
                {
                    // Id cố định theo external_id (UUID v5, cùng công thức AI_service): xem PlaceIds.
                    Id = PlaceIds.FromExternalId(row.ExternalId),
                    ExternalId = row.ExternalId,
                    Name = row.Name,
                    Address = row.Address,
                    Lat = row.Lat,
                    Lng = row.Lng,
                    CategoryId = categories[row.Category].Id,
                    PriceMin = row.PriceMin,
                    PriceMax = row.PriceMax,
                    OpenHours = row.OpenHours,
                    Phone = row.Phone,
                    Source = PlaceSource.Imported,
                    DataProvider = row.DataProvider,
                    Status = PlaceStatus.Active,
                    SourceUpdatedAt = now,
                    CreatedAt = now,
                };
                places.Add(place);
                places.AddTags(row.Tags.Select(t => new PlaceTag { PlaceId = place.Id, TagId = tags[t].Id, CreatedAt = now }));
                places.AddImages(row.Images.Select((url, i) => new PlaceImage { PlaceId = place.Id, Url = url, SortOrder = i, CreatedAt = now }));
                images += row.Images.Count;
            }

            report = new PlaceImportReport(
                dryRun, rows.Count + errors.Count, rows.Count, toCreate.Count, rows.Count - toCreate.Count,
                newCategories, newTags, images, errors, dropped);
        }

        if (dryRun)
        {
            await locks.RunAndRollbackAsync(ImportLockKey, Work, ct);
        }
        else
        {
            await locks.RunAsync(ImportLockKey, Work, ct);
        }

        return report!;
    }

    /// <summary>Ánh xạ danh mục, tag (quyết định 17/11/2026); dòng có danh mục nguồn chưa ánh xạ thành lỗi, không nạp.</summary>
    private static (IReadOnlyList<PlaceImportRow> Rows, IReadOnlyList<PlaceImportError> Errors, Dictionary<string, int> Dropped)
        ApplyMapping(IReadOnlyList<PlaceImportRow> rows, IReadOnlyList<PlaceImportError> errors)
    {
        var mapped = new List<PlaceImportRow>();
        var allErrors = errors.ToList();
        var dropped = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var result = ScrapedPlaceMapping.Apply(row);
            foreach (var tag in result.DroppedTags)
            {
                dropped[tag] = dropped.GetValueOrDefault(tag) + 1;
            }

            if (result.Row is { } ok)
            {
                mapped.Add(ok);
            }
            else
            {
                allErrors.Add(new PlaceImportError(row.Line, row.ExternalId, [result.Error!]));
            }
        }

        return (mapped, allErrors.OrderBy(e => e.Line).ToList(), dropped);
    }
}
