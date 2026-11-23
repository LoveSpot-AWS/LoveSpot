using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lovespot.Tools;

/// <summary>
/// Loại quán theo danh sách cố định (data/exclude-venues.json) khỏi các file CSV của bộ dữ liệu trước khi đóng gói: dòng rác khi
/// cào, quán không có thật. Một dòng bị loại khi một trong các cột id (venue_id, external_id, uuid, venue_uuid) trùng venue_id hoặc
/// uuid trong danh sách; dùng chung cho venues_master.csv, reviews.csv (bỏ mọi review của quán) và file nhập PostgreSQL. Các dòng
/// còn lại giữ nguyên từng byte, giữ BOM.
/// </summary>
public static class VenueExclusion
{
    public static readonly string[] IdColumns = ["venue_id", "external_id", "uuid", "venue_uuid"];

    /// <param name="VenueId">venue_id của AI_service, cũng là external_id trong file nhập (ví dụ prod_r_…).</param>
    /// <param name="Uuid">uuid (Place.Id, UUID v5 của external_id); có thể bỏ trống.</param>
    /// <param name="Reason">Lý do loại, bắt buộc.</param>
    public sealed record Venue(string VenueId, string? Uuid, string? Name, string Reason);

    public sealed record ExcludeList(IReadOnlyList<Venue> Venues)
    {
        public IReadOnlySet<string> Keys { get; } = Venues
            .SelectMany(v => new[] { v.VenueId, v.Uuid })
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k!.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <param name="Removed">Dòng bị loại: số dòng trong file vào (tính từ 1, dòng 1 là tiêu đề) và giá trị id khớp.</param>
    public sealed record Report(int RowsBefore, int RowsAfter, IReadOnlyList<(int Line, string Id)> Removed, IReadOnlyList<string> IdColumnsUsed);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    };

    private sealed record ListFile(List<Venue>? Venues);

    /// <summary>Đọc danh sách; mỗi quán phải có venue_id và reason.</summary>
    public static ExcludeList Load(string json)
    {
        ListFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ListFile>(json, Json);
        }
        catch (JsonException ex)
        {
            throw new FormatException("Danh sách loại quán không phải JSON hợp lệ: " + ex.Message);
        }

        var venues = file?.Venues ?? throw new FormatException("Danh sách loại quán thiếu mảng \"venues\".");
        for (var i = 0; i < venues.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(venues[i]?.VenueId) || string.IsNullOrWhiteSpace(venues[i]!.Reason))
            {
                throw new FormatException($"Quán thứ {i + 1} trong danh sách loại thiếu venue_id hoặc reason.");
            }
        }

        return new ExcludeList(venues);
    }

    public static (string Output, Report Report) Apply(string csv, ExcludeList list)
    {
        var bom = csv.StartsWith('﻿') ? "﻿" : string.Empty;
        var records = ReviewSanitizer.ParseRaw(csv, bom.Length);
        if (records.Count == 0) throw new FormatException("File trống.");

        var header = records[0].Fields.Select(f => ReviewSanitizer.Unquote(f).Trim().ToLowerInvariant()).ToList();
        var idIndexes = IdColumns.Select(c => (Name: c, Index: header.IndexOf(c))).Where(x => x.Index >= 0).ToList();
        if (idIndexes.Count == 0)
        {
            throw new FormatException($"Không có cột id quán ({string.Join(", ", IdColumns)}).");
        }

        var removed = new List<(int, string)>();
        var output = new StringBuilder(csv.Length);
        output.Append(bom);
        for (var r = 0; r < records.Count; r++)
        {
            var (fields, terminator, line) = records[r];
            if (fields.Count != header.Count)
            {
                throw new FormatException($"Dòng {line}: có {fields.Count} cột, tiêu đề có {header.Count} cột.");
            }

            if (r > 0)
            {
                var match = idIndexes
                    .Select(x => ReviewSanitizer.Unquote(fields[x.Index]).Trim())
                    .FirstOrDefault(v => v.Length > 0 && list.Keys.Contains(v));
                if (match is not null)
                {
                    removed.Add((line, match));
                    continue;
                }
            }

            output.AppendJoin(',', fields).Append(terminator);
        }

        var rows = records.Count - 1;
        return (output.ToString(), new Report(rows, rows - removed.Count, removed, idIndexes.Select(x => x.Name).ToList()));
    }
}

/// <summary>Lệnh exclude-venues: loại quán theo danh sách khỏi một file CSV, in id và số dòng đã loại.</summary>
public static class ExcludeVenuesCommand
{
    public static int Run(string[] args)
    {
        if (args.Length != 4)
        {
            Console.Error.WriteLine("Cách dùng: Lovespot.Tools exclude-venues <danh-sách.json> <vào.csv> <ra.csv>");
            return 1;
        }

        var (listPath, input, output) = (args[1], args[2], args[3]);
        foreach (var path in new[] { listPath, input })
        {
            if (!File.Exists(path))
            {
                Console.Error.WriteLine($"Không tìm thấy file: {path}");
                return 1;
            }
        }

        if (Path.GetFullPath(input) == Path.GetFullPath(output))
        {
            Console.Error.WriteLine("File ra phải khác file vào (không ghi đè dữ liệu gốc).");
            return 1;
        }

        var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
        string text;
        VenueExclusion.ExcludeList list;
        try
        {
            list = VenueExclusion.Load(File.ReadAllText(listPath, utf8));
            text = File.ReadAllText(input, utf8);
        }
        catch (DecoderFallbackException)
        {
            Console.Error.WriteLine("File không phải UTF-8 hợp lệ.");
            return 1;
        }
        catch (FormatException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }

        string result;
        VenueExclusion.Report report;
        try
        {
            (result, report) = VenueExclusion.Apply(text, list);
        }
        catch (FormatException ex)
        {
            Console.Error.WriteLine("File không hợp lệ: " + ex.Message);
            return 1;
        }

        File.WriteAllText(output, result, new UTF8Encoding(false));
        Console.WriteLine($"Loại quán {input} → {output} (so theo cột {string.Join(", ", report.IdColumnsUsed)})");
        Console.WriteLine($"  Dòng dữ liệu: {report.RowsBefore} → {report.RowsAfter}; loại {report.Removed.Count} dòng.");
        foreach (var group in report.Removed.GroupBy(x => x.Id))
        {
            Console.WriteLine($"  {group.Key}: {group.Count()} dòng (dòng {string.Join(", ", group.Select(x => x.Line))})");
        }

        return 0;
    }
}
