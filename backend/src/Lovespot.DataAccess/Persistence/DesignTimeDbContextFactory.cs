using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Lovespot.DataAccess.Persistence;

/// <summary>
/// Cho công cụ EF (dotnet ef migrations add/bundle, efbundle khi deploy) tạo DbContext mà không phải dựng cả API
/// (tránh phụ thuộc cấu hình đăng nhập, bản giả…). Chuỗi kết nối: biến môi trường ConnectionStrings__Default; efbundle
/// nhận --connection thì dùng giá trị đó. Tạo migration không cần kết nối thật.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Port=5432;Database=lovespot;Username=lovespot";
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);
    }
}
