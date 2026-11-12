using Lovespot.Api.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Lovespot.UnitTests;

/// <summary>Chế độ Demo chỉ bật được ở Staging; bật ở Production thì API từ chối khởi động (tài liệu kiến trúc, mục 7).</summary>
public class DemoModeTests
{
    private const string Code = "staging-shared-code-123";

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    [InlineData("staging")]          // phân biệt hoa thường: chỉ đúng "Staging"
    public void Enabling_demo_outside_staging_refuses_to_start(string environment) =>
        Assert.NotNull(DemoMode.Validate(environment, enabled: true, Code));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short-code")]
    [InlineData("            ")]
    public void Staging_demo_requires_access_code(string? code) =>
        Assert.NotNull(DemoMode.Validate("Staging", enabled: true, code));

    [Fact]
    public void Staging_demo_with_code_is_valid() => Assert.Null(DemoMode.Validate("Staging", enabled: true, Code));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Disabled_demo_is_always_valid(string environment) => Assert.Null(DemoMode.Validate(environment, enabled: false, null));

    [Theory]
    [InlineData("Development", false, true)]
    [InlineData("Staging", true, true)]
    [InlineData("Staging", false, false)]
    [InlineData("Production", true, false)]   // Production không bao giờ dùng bản giả, kể cả khi lỡ đặt Demo:Enabled
    [InlineData("Production", false, false)]
    public void Fakes_allowed_only_in_development_or_staging_demo(string environment, bool demo, bool allowed)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Demo:Enabled"] = demo ? "true" : "false",
        }).Build();
        Assert.Equal(allowed, DemoMode.FakesAllowed(new Env(environment), config));
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Lovespot.Api";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
