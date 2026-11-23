using System.Text;

namespace Lovespot.Tools;

/// <summary>Lệnh sanitize-reviews: đọc, làm sạch, ghi file và in báo cáo trước/sau (chỉ số lượng, không in nội dung bị che).</summary>
public static class SanitizeReviewsCommand
{
    public static int Run(string[] args)
    {
        if (args.Length != 3)
        {
            Console.Error.WriteLine("Cách dùng: Lovespot.Tools sanitize-reviews <vào.csv> <ra.csv>");
            return 1;
        }

        var (input, output) = (args[1], args[2]);
        if (!File.Exists(input))
        {
            Console.Error.WriteLine($"Không tìm thấy file: {input}");
            return 1;
        }

        if (Path.GetFullPath(input) == Path.GetFullPath(output))
        {
            Console.Error.WriteLine("File ra phải khác file vào (không ghi đè dữ liệu gốc).");
            return 1;
        }

        string text;
        try
        {
            text = File.ReadAllText(input, new UTF8Encoding(false, throwOnInvalidBytes: true));
        }
        catch (DecoderFallbackException)
        {
            Console.Error.WriteLine("File không phải UTF-8 hợp lệ.");
            return 1;
        }

        string clean;
        ReviewSanitizer.Report report;
        try
        {
            (clean, report) = ReviewSanitizer.Sanitize(text);
        }
        catch (FormatException ex)
        {
            Console.Error.WriteLine("File không hợp lệ: " + ex.Message);
            return 1;
        }

        var before = ReviewSanitizer.Count(text);
        File.WriteAllText(output, clean, new UTF8Encoding(false));

        string Line(IReadOnlyDictionary<ReviewSanitizer.Kind, int> c) =>
            $"số điện thoại {c[ReviewSanitizer.Kind.Phone]}, email {c[ReviewSanitizer.Kind.Email]}, URL {c[ReviewSanitizer.Kind.Url]}, "
            + $"Instagram {c[ReviewSanitizer.Kind.Instagram]}, số tài khoản {c[ReviewSanitizer.Kind.BankAccount]}";

        Console.WriteLine($"Làm sạch {input} → {output}");
        Console.WriteLine($"  Dòng dữ liệu: {report.Rows} (không đổi). Cột author: {(report.AuthorRemoved ? "đã bỏ" : "không có")}.");
        Console.WriteLine($"  Trước, mẫu khớp trong toàn file: {Line(before)}.");
        Console.WriteLine($"  Đã che trong review_text: {Line(report.Masked)}; {report.ReviewsChanged} review bị sửa.");
        Console.WriteLine($"  Sau, quét lại toàn file: {Line(report.RemainingInFile)}.");
        if (report.RemainingInFile.Values.Sum() > 0)
        {
            Console.Error.WriteLine("LỖI: vẫn còn mẫu chưa che (ngoài cột review_text?); không dùng file này để chia sẻ.");
            return 3;
        }

        return 0;
    }
}
