using Microsoft.Extensions.Configuration;

namespace Lovespot.Business.Places;

/// <summary>
/// BR-PLC-23: nguồn dữ liệu (places.data_provider) được phép nhập ở môi trường hiện tại, theo cấu hình
/// <c>Places:AllowedDataProviders</c>. Development, Staging: osm, prod_r, pilot_p; Production: chỉ osm (nguồn có giấy phép độc
/// quyền chỉ dùng cho phát triển, staging, demo). Thiếu cấu hình thì không nguồn nào được phép (mặc định an toàn), ở mọi môi trường.
/// Cấu hình nhận mảng JSON (["osm", "prod_r"]) hoặc một chuỗi phân cách bằng dấu phẩy (biến môi trường
/// Places__AllowedDataProviders=osm,prod_r); không phân biệt hoa thường.
/// </summary>
public sealed class DataProviderPolicy
{
    public const string ConfigKey = "Places:AllowedDataProviders";

    private DataProviderPolicy(IReadOnlySet<string>? allowed) => Allowed = allowed;

    /// <summary>Nguồn được phép; null khi chưa cấu hình.</summary>
    public IReadOnlySet<string>? Allowed { get; }

    public static DataProviderPolicy FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(ConfigKey);
        if (!section.Exists()) return new DataProviderPolicy(null);

        var values = section.Value is { } single
            ? single.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : section.GetChildren().Select(c => c.Value?.Trim() ?? string.Empty).Where(v => v.Length > 0);
        return new DataProviderPolicy(values.Select(v => v.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal));
    }

    public static DataProviderPolicy Of(params string[] allowed) =>
        new(allowed.Select(v => v.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal));

    public static DataProviderPolicy NotConfigured { get; } = new(null);

    public bool IsAllowed(string dataProvider) => Allowed?.Contains(dataProvider.ToLowerInvariant()) == true;

    /// <summary>Lỗi của một dòng có nguồn không được phép (báo cho đội vận hành, không phải lỗi nghiệp vụ trả về API).</summary>
    public string RejectMessage(string dataProvider) =>
        $"Nguồn dữ liệu \"{dataProvider}\" không được phép nhập ở môi trường này (BR-PLC-23). {ConfigKey}: "
        + (Allowed is null ? "chưa cấu hình, nên không nguồn nào được phép."
            : Allowed.Count == 0 ? "trống." : string.Join(", ", Allowed.Order(StringComparer.Ordinal)) + ".");
}
