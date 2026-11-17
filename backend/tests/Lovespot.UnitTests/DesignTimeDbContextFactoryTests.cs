using Lovespot.DataAccess.Persistence;

namespace Lovespot.UnitTests;

/// <summary>
/// Công cụ EF đọc ConnectionStrings:Default giống API (appsettings, appsettings.{môi trường}, user-secrets, biến môi trường), để
/// `dotnet ef database update` không còn lỗi "No password has been provided" khi chưa đặt biến môi trường.
/// </summary>
[Collection(nameof(EnvironmentVariableCollection))]
public sealed class DesignTimeDbContextFactoryTests : IDisposable
{
    private const string EnvName = "ConnectionStrings__Default";
    private readonly string _dir = Directory.CreateTempSubdirectory("lovespot-ef-").FullName;
    private readonly string _secretsId = "lovespot-test-" + Guid.NewGuid().ToString("N");
    private readonly string? _envBefore = Environment.GetEnvironmentVariable(EnvName);

    public DesignTimeDbContextFactoryTests() => Environment.SetEnvironmentVariable(EnvName, null);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvName, _envBefore);
        Directory.Delete(_dir, recursive: true);
    }

    private void Json(string file, string connection) =>
        File.WriteAllText(Path.Combine(_dir, file), $$"""{ "ConnectionStrings": { "Default": "{{connection}}" } }""");

    private string Resolve(string environment = "Development") =>
        DesignTimeDbContextFactory.ResolveConnectionString(_dir, environment, _secretsId);

    [Fact]
    public void Environment_file_overrides_base_appsettings()
    {
        Json("appsettings.json", "Host=base");
        Json("appsettings.Development.json", "Host=dev;Password=from-file");
        Assert.Equal("Host=dev;Password=from-file", Resolve());
        Assert.Equal("Host=base", Resolve("Staging"));
    }

    [Fact]
    public void Environment_variable_overrides_files()
    {
        Json("appsettings.Development.json", "Host=dev");
        Environment.SetEnvironmentVariable(EnvName, "Host=env");
        Assert.Equal("Host=env", Resolve());
    }

    [Fact]
    public void Empty_value_falls_back_to_local_default_without_password()
    {
        Json("appsettings.json", "");
        Assert.Equal(DesignTimeDbContextFactory.FallbackConnectionString, Resolve());
        Assert.DoesNotContain("Password", DesignTimeDbContextFactory.FallbackConnectionString);
    }
}

/// <summary>Test đổi biến môi trường của tiến trình: không chạy song song với nhau.</summary>
[CollectionDefinition(nameof(EnvironmentVariableCollection), DisableParallelization = true)]
public sealed class EnvironmentVariableCollection;
