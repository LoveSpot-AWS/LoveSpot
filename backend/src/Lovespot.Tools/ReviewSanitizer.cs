using System.Text;
using System.Text.RegularExpressions;

namespace Lovespot.Tools;

/// <summary>
/// Làm sạch reviews.csv trước khi chia sẻ gói dữ liệu (gói v2, 17/11/2026; v3 thêm Instagram, số tài khoản ngân hàng): bỏ cột
/// author; trong review_text che số điện thoại, email, URL, tên Instagram, số tài khoản ngân hàng bằng <see cref="Mask"/>. Các cột khác giữ nguyên từng byte (kể cả nháy kép), không đổi số dòng, giữ BOM và ký tự
/// xuống dòng. Sau khi che, quét lại toàn bộ file: còn mẫu nào khớp thì báo để dừng đóng gói.
/// </summary>
public static partial class ReviewSanitizer
{
    public const string Mask = "[đã ẩn]";

    /// <summary>Thân link: không khoảng trắng, nháy, ngoặc; ký tự cuối không phải dấu câu.</summary>
    private const string UrlBody = @"[^\s""'<>()\[\]{}]*[^\s""'<>()\[\]{}.,;:!?]";

    /// <summary>Đầu số điện thoại: không ngay sau chữ, số, "+", ".".</summary>
    private const string PhoneBefore = @"(?<![\w+.])";

    /// <summary>Cuối số điện thoại: không có chữ số liền sau.</summary>
    private const string PhoneAfter = @"(?!\d)";

    /// <summary>UUID đầy đủ (8-4-4-4-12): chỗ khớp nằm trong UUID thì không che (venue_uuid có nhóm như 1800-, 0123-4567).</summary>
    [GeneratedRegex(@"[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}")]
    private static partial Regex UuidRegex();

    public enum Kind { Email, Url, Phone, Instagram, BankAccount }

    /// <summary>Tên Instagram: chữ Latin không dấu, số, "." "_", không kết thúc bằng dấu chấm.</summary>
    private const string Handle = @"[A-Za-z0-9._]{1,29}[A-Za-z0-9_]";

    /// <summary>Link Instagram (gói v3): instagram.com/tên, instagr.am/tên, có hoặc không có http(s)://, www.</summary>
    [GeneratedRegex(@"(?<![\w.@])(?:https?://)?(?:www\.)?(?:instagram\.com|instagr\.am)/" + Handle + @"/?", RegexOptions.IgnoreCase)]
    private static partial Regex InstagramUrlRegex();

    /// <summary>
    /// Tên Instagram (gói v3): "@tên" (che cả "@"), hoặc tên sau từ khóa ig, insta, instagram có dấu ":" hay "-" ("ig: tên",
    /// "Check my instagram: tên"; chỉ che phần tên, giữ từ khóa). Tên phải đứng riêng: "instagram của quán", "ig post" không khớp.
    /// </summary>
    [GeneratedRegex(
        @"(?<![\w@.])@" + Handle + @"(?![\w@])" +
        @"|(?<=(?<!\w)(?:ig|insta|instagram)\s*[:\-]\s*@?)" + Handle + @"(?![\w@])",
        RegexOptions.IgnoreCase)]
    private static partial Regex InstagramHandleRegex();

    /// <summary>Từ khóa tài khoản ngân hàng: stk, tk, số tài khoản, chuyển khoản, ngân hàng, bank và tên ngân hàng.</summary>
    private const string BankKeyword =
        @"(?<!\w)(?:stk|số\s*tk|số\s*tài\s*khoản|tài\s*khoản|tk|ck|chuyển\s*khoản|ngân\s*hàng|bank|vcb|vietcombank|techcombank|tcb"
        + @"|mb\s*bank|mbbank|mb|acb|bidv|vietinbank|vtb|agribank|tpbank|vpbank|sacombank|shb|hdbank|ocb|vib|msb|nam\s*á\s*bank"
        + @"|seabank|eximbank|scb|lpbank|lienvietpostbank|abbank|bac\s*a\s*bank|pvcombank|kienlongbank|vietbank|baovietbank)(?!\w)";

    /// <summary>Dãy 8–19 chữ số, giữa các chữ số cho phép một dấu cách, chấm, gạch. Không phải số tiền chia nhóm 3 (12.500.000), ngày.</summary>
    private const string AccountNumber =
        @"(?<![\w.,])(?!\d{1,3}(?:[.,]\d{3})+(?![\d]))(?!\d{1,2}[\-/.]\d{1,2}[\-/.]\d{2,4}(?!\d))"
        + @"(?!\d{4}[\-/.]\d{1,2}[\-/.]\d{1,2}(?!\d))\d(?:[\s.\-]?\d){7,18}(?![\d])";

    /// <summary>
    /// Số tài khoản ngân hàng (gói v3): dãy 8–19 chữ số đứng sau từ khóa trong cùng dòng (cách tối đa 40 ký tự không có chữ số),
    /// hoặc đứng trước tên ngân hàng (cách tối đa 20 ký tự). Chỉ che phần số. Số điện thoại đã che trước đó không tính lại.
    /// </summary>
    [GeneratedRegex(
        @"(?<=" + BankKeyword + @"[^\n\d]{0,40})" + AccountNumber +
        @"|" + AccountNumber + @"(?=[^\n\d]{0,20}" + BankKeyword + @")",
        RegexOptions.IgnoreCase)]
    private static partial Regex BankAccountRegex();

    /// <summary>Email: phần tên, @, tên miền có ít nhất một dấu chấm.</summary>
    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}")]
    private static partial Regex EmailRegex();

    /// <summary>
    /// URL: có http(s):// hoặc www.; link rút gọn bit.ly; tên miền trần có đuôi com, net, org, info, vn, gl, io (kèm đường dẫn nếu
    /// có). Không bắt đầu ngay sau chữ, số hay dấu chấm (tránh "v.v.", "Q.1", từ tiếng Việt có dấu). Link dừng trước khoảng trắng,
    /// nháy, ngoặc và không lấy dấu câu ở cuối (giữ "." cuối câu, nháy kép bao quanh).
    /// </summary>
    [GeneratedRegex(
        @"(?:https?://|www\.)" + UrlBody +
        @"|(?<![\w.@])bit\.ly/" + UrlBody +
        @"|(?<![\w.@-])(?:[A-Za-z0-9\-]+\.)+(?:com|net|org|info|vn|gl|io)(?:\.vn)?(?:/(?:" + UrlBody + @")?)?(?![\w])",
        RegexOptions.IgnoreCase)]
    private static partial Regex UrlRegex();

    /// <summary>
    /// Số điện thoại Việt Nam: 0 + 9 hoặc 10 chữ số (di động 0903 123 456, cố định 028 3823 4567), +84 hoặc 0084 + 9, 10 chữ số,
    /// mã vùng trong ngoặc (028) 3823 4567, tổng đài 1800, 1900. Giữa các chữ số cho phép một dấu cách, chấm hoặc gạch. Không bắt
    /// đầu giữa một số khác hay ngay sau dấu chấm (giá 1.200.000, ngày 2019-08-15 không khớp). Chỗ khớp nằm trong UUID thì bỏ qua
    /// (<see cref="UuidRegex"/>). Số dính gạch như "0912345678-0987654321" vẫn bị che.
    /// </summary>
    [GeneratedRegex(
        PhoneBefore + @"(?:(?:\+|00)84[\s.\-]?|0)(?:\d[\s.\-]?){8,9}\d" + PhoneAfter +
        @"|" + PhoneBefore + @"\(0\d{2,3}\)[\s.\-]?(?:\d[\s.\-]?){6,7}\d" + PhoneAfter +
        @"|" + PhoneBefore + @"1[89]00(?:[\s.\-]?\d){4,6}" + PhoneAfter)]
    private static partial Regex PhoneRegex();

    /// <summary>
    /// Thứ tự che: email trước (tránh URL, @tên bắt phần của email); link Instagram trước URL (tính là Instagram); URL (tránh số
    /// trong link); tên Instagram; số điện thoại; cuối cùng số tài khoản (số điện thoại đã che không bị tính là số tài khoản).
    /// </summary>
    public static IReadOnlyList<(Kind Kind, Regex Regex)> Patterns { get; } =
    [
        (Kind.Email, EmailRegex()), (Kind.Instagram, InstagramUrlRegex()), (Kind.Url, UrlRegex()),
        (Kind.Instagram, InstagramHandleRegex()), (Kind.Phone, PhoneRegex()), (Kind.BankAccount, BankAccountRegex()),
    ];

    public sealed record Report(
        int Rows,
        bool AuthorRemoved,
        IReadOnlyDictionary<Kind, int> Masked,
        int ReviewsChanged,
        IReadOnlyDictionary<Kind, int> RemainingInFile);

    /// <summary>Che mọi mẫu trong một đoạn văn; cộng số lần che theo loại vào <paramref name="counts"/>.</summary>
    public static string MaskText(string text, IDictionary<Kind, int>? counts = null)
    {
        foreach (var (kind, regex) in Patterns)
        {
            var uuids = UuidRegex().Matches(text);
            text = regex.Replace(text, m =>
            {
                if (uuids.Any(u => m.Index < u.Index + u.Length && u.Index < m.Index + m.Length)) return m.Value;
                if (counts is not null) counts[kind] = (counts.TryGetValue(kind, out var n) ? n : 0) + 1;
                return Mask;
            });
        }

        return text;
    }

    /// <summary>Số chỗ khớp từng loại trong đoạn văn (không che), theo cùng thứ tự với <see cref="MaskText"/>.</summary>
    public static Dictionary<Kind, int> Count(string text)
    {
        var counts = NewCounts();
        MaskText(text, counts);
        return counts;
    }

    public static (string Output, Report Report) Sanitize(string csv)
    {
        var bom = csv.StartsWith('﻿') ? "﻿" : string.Empty;
        var records = ParseRaw(csv, bom.Length);
        if (records.Count == 0) throw new FormatException("File trống.");

        var header = records[0].Fields.Select(f => Unquote(f).Trim().ToLowerInvariant()).ToList();
        var textIndex = header.IndexOf("review_text");
        if (textIndex < 0) throw new FormatException("Thiếu cột review_text.");
        var authorIndex = header.IndexOf("author");

        var masked = NewCounts();
        var changed = 0;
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
                var raw = fields[textIndex];
                var text = Unquote(raw);
                var clean = MaskText(text, masked);
                if (clean != text)
                {
                    changed++;
                    fields[textIndex] = Quote(clean, raw.StartsWith('"'));
                }
            }

            output.AppendJoin(',', fields.Where((_, i) => i != authorIndex)).Append(terminator);
        }

        var result = output.ToString();
        return (result, new Report(records.Count - 1, authorIndex >= 0, masked, changed, Count(result)));
    }

    private static Dictionary<Kind, int> NewCounts() => Enum.GetValues<Kind>().ToDictionary(k => k, _ => 0);

    internal static string Unquote(string raw) =>
        raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"' ? raw[1..^1].Replace("\"\"", "\"") : raw;

    private static string Quote(string value, bool wasQuoted) =>
        wasQuoted || value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    /// <summary>Tách CSV (RFC 4180) nhưng giữ nguyên văn từng ô (cả nháy kép) và ký tự xuống dòng của từng bản ghi.</summary>
    internal static List<(List<string> Fields, string Terminator, int Line)> ParseRaw(string text, int start)
    {
        var records = new List<(List<string>, string, int)>();
        var i = start;
        var line = 1;
        while (i < text.Length)
        {
            var recordLine = line;
            var fields = new List<string>();
            while (true)
            {
                var begin = i;
                if (i < text.Length && text[i] == '"')
                {
                    i++;
                    while (true)
                    {
                        if (i >= text.Length) throw new FormatException($"Dòng {recordLine}: thiếu dấu nháy kép đóng.");
                        if (text[i] == '"')
                        {
                            if (i + 1 < text.Length && text[i + 1] == '"') { i += 2; continue; }
                            i++;
                            break;
                        }

                        if (text[i] == '\n') line++;
                        i++;
                    }

                    if (i < text.Length && text[i] is not (',' or '\r' or '\n'))
                    {
                        throw new FormatException($"Dòng {recordLine}: có ký tự sau dấu nháy kép đóng.");
                    }
                }
                else
                {
                    while (i < text.Length && text[i] is not (',' or '\r' or '\n')) i++;
                }

                fields.Add(text[begin..i]);
                if (i < text.Length && text[i] == ',') { i++; continue; }
                break;
            }

            var terminator = string.Empty;
            if (i < text.Length)
            {
                terminator = text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? "\r\n" : text[i].ToString();
                i += terminator.Length;
                line++;
            }

            records.Add((fields, terminator, recordLine));
        }

        return records;
    }
}
