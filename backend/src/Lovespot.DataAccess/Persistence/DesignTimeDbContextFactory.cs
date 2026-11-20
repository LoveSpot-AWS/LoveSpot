using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Lovespot.DataAccess.Persistence;

/// <summary>
/// Cho công cụ EF (dotnet ef migrations add, database update, bundle; efbundle khi deploy) tạo DbContext mà không phải dựng cả API
/// (tránh phụ thuộc cấu hình đăng nhập, bản giả…). Tạo migration không cần kết nối thật.
/// <para>
/// ConnectionStrings:Default đọc giống API, nguồn sau đè nguồn trước: appsettings.json, appsettings.{môi trường}.json của project
/// khởi động (-s src/Lovespot.Api), user-secrets của API (id <see cref="ApiUserSecretsId"/>), biến môi trường
/// ConnectionStrings__Default. Môi trường lấy từ ASPNETCORE_ENVIRONMENT hoặc DOTNET_ENVIRONMENT, bỏ trống là Development (công cụ EF
/// chạy ở máy dev). efbundle nhận --connection thì dùng giá trị đó. Không ghi mật khẩu vào file trong repo.
/// </para>
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    /// <summary>Trùng UserSecretsId trong Lovespot.Api.csproj.</summary>
    public const string ApiUserSecretsId = "lovespot-api";

    public const string FallbackConnectionString = "Host=localhost;Port=5432;Database=lovespot;Username=lovespot";

    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ResolveConnectionString()).Options);

    /// <param name="baseDirectory">Thư mục chứa appsettings*.json; bỏ trống là thư mục build của project khởi động.</param>
    /// <param name="environment">Bỏ trống thì đọc biến môi trường như mô tả ở trên.</param>
    /// <param name="userSecretsId">Bỏ trống là user-secrets của API; test truyền id riêng để không đọc bí mật của máy chạy test.</param>
    public static string ResolveConnectionString(string? baseDirectory = null, string? environment = null, string? userSecretsId = null)
    {
        environment ??= Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? "Development";
        var configuration = new ConfigurationBuilder()
            .SetBasePath(baseDirectory ?? AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile($"appsettings.{environment}.json", optional: true)
            .AddUserSecrets(userSecretsId ?? ApiUserSecretsId, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();
        var value = configuration.GetConnectionString("Default");
        return string.IsNullOrWhiteSpace(value) ? FallbackConnectionString : value;
    }
}
