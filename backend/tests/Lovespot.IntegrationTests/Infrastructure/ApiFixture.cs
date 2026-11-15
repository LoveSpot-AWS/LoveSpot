using Lovespot.Api.BackgroundJobs;
using Lovespot.DataAccess.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Lovespot.IntegrationTests.Infrastructure;

/// <summary>
/// Một API chạy trong tiến trình test cho cả bộ test, trên database lovespot_test có sẵn (owner lovespot).
/// Mỗi lần chạy: xóa và dựng lại schema public, chạy migration, db/sql/001, 002 và dữ liệu nền dev_seed.sql; chạy xong thì xóa
/// schema lần nữa. Chuỗi kết nối: biến môi trường LOVESPOT_TEST_DB (CI đặt), mặc định là PostgreSQL local của máy dev.
/// Môi trường Development để dùng bản giả: đăng nhập dev, cổng thanh toán, AI, Cognito. Khóa giả lấy từ appsettings.Development.json
/// hoặc biến môi trường của workflow (Auth__Dev__SigningKey, Security__IdentifierHashKey, Security__ClientIpHashKey,
/// Payments__Fake__Secret).
/// Việc định kỳ không tự chạy; test gọi trực tiếp qua endpoint /api/dev hoặc service.
/// </summary>
public sealed class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static string ConnectionString =>
        Environment.GetEnvironmentVariable("LOVESPOT_TEST_DB")
        ?? "Host=localhost;Port=5432;Database=lovespot_test;Username=lovespot;Password=lovespot";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // UseSetting có hiệu lực ngay khi Program.cs đọc cấu hình lúc đăng ký service; ConfigureAppConfiguration thì không
        // (Program.cs sẽ lấy chuỗi kết nối của appsettings.Development.json, tức database dev).
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Logging:LogLevel:Default"] = "Warning",
            ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Error",
        }));
        builder.ConfigureServices(services =>
        {
            var jobs = services.Where(d => d.ImplementationType == typeof(ScheduledJobsService)).ToList();
            foreach (var d in jobs)
            {
                services.Remove(d);
            }

            services.AddSingleton<IStartupFilter, TestClientIpStartupFilter>();
        });
    }

    /// <summary>
    /// TestServer không có IP người gọi. Header X-Test-Client-Ip (chỉ có trong test) đặt IP kết nối, chạy trước ForwardedHeaders,
    /// để thử giới hạn theo IP của Guest (BR-AI-19). Không gửi header thì IP để trống như trước.
    /// </summary>
    private sealed class TestClientIpStartupFilter : IStartupFilter
    {
        public const string Header = "X-Test-Client-Ip";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(Header, out var ip) && System.Net.IPAddress.TryParse(ip, out var parsed))
                {
                    context.Connection.RemoteIpAddress = parsed;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }

    public async Task InitializeAsync()
    {
        await ResetSchemaAsync();
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;
            var target = new NpgsqlConnectionStringBuilder(db.GetConnectionString()).Database;
            if (target != new NpgsqlConnectionStringBuilder(ConnectionString).Database)
            {
                throw new InvalidOperationException($"API trong test đang trỏ tới database '{target}', không phải database test.");
            }

            await db.MigrateAsync();
        }

        foreach (var file in new[] { "001_audit_logs.sql", "002_enable_audit.sql", "dev_seed.sql" })
        {
            await ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", file)));
        }
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await ResetSchemaAsync();
    }

    public static async Task ExecuteAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        await cmd.ExecuteNonQueryAsync();
    }

    public static async Task<T?> ScalarAsync<T>(string sql, params (string Name, object Value)[] args)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        var v = await cmd.ExecuteScalarAsync();
        return v is null or DBNull ? default : (T)Convert.ChangeType(v, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }

    /// <summary>Chạy một việc với service của API (ví dụ việc định kỳ, nạp địa điểm), trong scope riêng.</summary>
    public async Task<T> WithServiceAsync<TService, T>(Func<TService, Task<T>> work) where TService : notnull
    {
        using var scope = Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>Chỉ xóa schema của database tên kết thúc bằng _test, để không bao giờ xóa nhầm database dev hay thật.</summary>
    private static Task ResetSchemaAsync()
    {
        var database = new NpgsqlConnectionStringBuilder(ConnectionString).Database;
        if (database is null || !database.EndsWith("_test", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Integration test chỉ chạy trên database tên *_test (đang trỏ tới '{database}').");
        }

        return ExecuteAsync("DROP SCHEMA IF EXISTS public CASCADE; CREATE SCHEMA public;");
    }
}

/// <summary>Mọi test dùng chung một API và một database, chạy lần lượt (tham số vận hành, việc định kỳ dùng chung).</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
