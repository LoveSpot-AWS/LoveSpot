using Lovespot.Business.Places;
using Microsoft.Extensions.Configuration;

namespace Lovespot.UnitTests;

/// <summary>BR-PLC-23: đọc Places:AllowedDataProviders; thiếu cấu hình thì không nguồn nào được phép.</summary>
public class DataProviderPolicyTests
{
    private static DataProviderPolicy From(params (string Key, string? Value)[] values) =>
        DataProviderPolicy.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build());

    [Fact]
    public void Missing_config_allows_nothing()
    {
        var policy = From(("Places:Other", "x"));
        Assert.Null(policy.Allowed);
        Assert.False(policy.IsAllowed("osm"));
        Assert.Contains("chưa cấu hình", policy.RejectMessage("osm"));
    }

    [Fact]
    public void Array_config_is_case_insensitive()
    {
        var policy = From(("Places:AllowedDataProviders:0", "OSM"), ("Places:AllowedDataProviders:1", " prod_r "));
        Assert.True(policy.IsAllowed("osm"));
        Assert.True(policy.IsAllowed("PROD_R"));
        Assert.False(policy.IsAllowed("pilot_p"));
        Assert.EndsWith("Places:AllowedDataProviders: osm, prod_r.", policy.RejectMessage("pilot_p"));
    }

    [Fact]
    public void Comma_separated_value_from_environment_variable()
    {
        var policy = From(("Places:AllowedDataProviders", "osm, pilot_p"));
        Assert.True(policy.IsAllowed("pilot_p"));
        Assert.False(policy.IsAllowed("prod_r"));
    }

    [Fact]
    public void Empty_value_allows_nothing()
    {
        var policy = From(("Places:AllowedDataProviders", ""));
        Assert.NotNull(policy.Allowed);
        Assert.False(policy.IsAllowed("osm"));
        Assert.EndsWith("trống.", policy.RejectMessage("osm"));
    }

    private static string ToolsDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Lovespot.Tools");
            if (Directory.Exists(candidate)) return candidate;
        }

        throw new DirectoryNotFoundException("Không tìm thấy src/Lovespot.Tools.");
    }

    /// <summary>Cấu hình thật của Lovespot.Tools theo môi trường (appsettings.json + appsettings.{môi trường}.json).</summary>
    [Theory]
    [InlineData("Development", new[] { "osm", "pilot_p", "prod_r" })]
    [InlineData("Staging", new[] { "osm", "pilot_p", "prod_r" })]
    [InlineData("Production", new[] { "osm" })]
    public void Tools_config_per_environment(string environment, string[] expected)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(ToolsDir())
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile($"appsettings.{environment}.json", optional: false)
            .Build();
        Assert.Equal(expected, DataProviderPolicy.FromConfiguration(configuration).Allowed!.Order(StringComparer.Ordinal));
    }

    /// <summary>appsettings.json chung không được cấu hình nguồn: môi trường không có file riêng thì từ chối hết.</summary>
    [Fact]
    public void Tools_base_config_has_no_providers()
    {
        var configuration = new ConfigurationBuilder().SetBasePath(ToolsDir()).AddJsonFile("appsettings.json").Build();
        Assert.Null(DataProviderPolicy.FromConfiguration(configuration).Allowed);
    }
}
