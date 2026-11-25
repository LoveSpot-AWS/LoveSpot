namespace Lovespot.Api.Auth;

/// <summary>
/// Origin được phép gọi API từ trình duyệt (CORS). Gộp hai nguồn:
/// - <c>Cors:AllowedOrigins</c>: mảng (appsettings, hoặc <c>Cors__AllowedOrigins__0</c> lấy từ PUBLIC_URL của staging);
/// - <c>Cors:PublicOrigins</c>: chuỗi phân cách dấu phẩy (biến PUBLIC_ORIGINS của staging), để một staging chạy được qua nhiều địa
///   chỉ cùng lúc, ví dụ <c>https://18.138.17.19.sslip.io,https://dxxxx.cloudfront.net</c> (docs/deploy-staging.md mục 14).
/// Web, web quản trị gọi API cùng origin bằng đường dẫn tương đối nên không cần CORS; danh sách này chỉ dùng khi trình duyệt gọi
/// từ origin khác. Mỗi giá trị phải là origin đầy đủ (scheme và host, không có đường dẫn, không có dấu / ở cuối); sai thì báo lỗi
/// lúc khởi động thay vì để CORS âm thầm không khớp.
/// </summary>
public static class CorsOrigins
{
    public const string AllowedOriginsKey = "Cors:AllowedOrigins";
    public const string PublicOriginsKey = "Cors:PublicOrigins";

    public static string[] Read(IConfiguration configuration)
    {
        var listed = configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [];
        var csv = (configuration[PublicOriginsKey] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return listed.Select(o => o.Trim()).Concat(csv)
            .Where(o => o.Length > 0)
            .Select(Validate)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string Validate(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || !string.Equals(uri.GetLeftPart(UriPartial.Authority), origin, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"CORS origin không hợp lệ: \"{origin}\". Cần dạng https://host[:port], không có đường dẫn, không có dấu / ở cuối.");
        }

        return origin;
    }
}
