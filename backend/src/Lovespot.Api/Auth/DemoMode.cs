namespace Lovespot.Api.Auth;

/// <summary>
/// Chế độ Demo cho môi trường Staging (tài liệu kiến trúc, mục 7): đăng nhập thử bằng mã truy cập chung (POST /api/demo/token)
/// và cho phép các bản giả (thanh toán, AI, Cognito). Chỉ bật được khi ASPNETCORE_ENVIRONMENT = Staging; bật ở môi trường khác,
/// nhất là Production, thì API từ chối khởi động. Chỉ dùng dữ liệu thử.
/// Cấu hình: Demo__Enabled=true, Demo__AccessCode=&lt;mã chung, tối thiểu 12 ký tự&gt;.
/// </summary>
public static class DemoMode
{
    public const string Section = "Demo";
    public const string StagingEnvironment = "Staging";
    public const int MinAccessCodeLength = 12;

    public static bool Enabled(IConfiguration configuration) =>
        string.Equals(configuration[$"{Section}:Enabled"], "true", StringComparison.OrdinalIgnoreCase);

    public static string? AccessCode(IConfiguration configuration) => configuration[$"{Section}:AccessCode"];

    /// <summary>Demo đang bật hợp lệ: môi trường Staging và Demo:Enabled.</summary>
    public static bool IsActive(IHostEnvironment env, IConfiguration configuration) =>
        env.EnvironmentName == StagingEnvironment && Enabled(configuration);

    /// <summary>Các bản giả (đăng nhập dev, thanh toán, AI, Cognito) dùng được: Development, hoặc Staging đang bật Demo.</summary>
    public static bool FakesAllowed(IHostEnvironment env, IConfiguration configuration) =>
        env.IsDevelopment() || IsActive(env, configuration);

    /// <returns>Lỗi cấu hình khiến API phải từ chối khởi động, hoặc null khi hợp lệ.</returns>
    public static string? Validate(string environmentName, bool enabled, string? accessCode)
    {
        if (!enabled)
        {
            return null;
        }

        if (environmentName != StagingEnvironment)
        {
            return $"Demo:Enabled chỉ dùng ở môi trường {StagingEnvironment} (đang là {environmentName}).";
        }

        return accessCode is { Length: >= MinAccessCodeLength } && !string.IsNullOrWhiteSpace(accessCode)
            ? null
            : $"Demo:AccessCode phải có ít nhất {MinAccessCodeLength} ký tự.";
    }
}
