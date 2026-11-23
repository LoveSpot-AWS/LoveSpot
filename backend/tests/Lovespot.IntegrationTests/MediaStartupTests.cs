using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Lovespot.IntegrationTests;

/// <summary>Kho ảnh (BR-PLC-24): bản giả chỉ dùng ở Development; S3 thiếu bucket, region thì API từ chối khởi động.</summary>
public sealed class MediaStartupTests
{
    private sealed class Factory(string environment, IReadOnlyDictionary<string, string?> settings) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:Default", ApiFixture.ConnectionString);
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        }
    }

    private static readonly Dictionary<string, string?> Production = new()
    {
        ["Auth:Mode"] = "Cognito",
        ["Auth:Authority"] = "https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_TestPool1",
        ["Auth:Audience"] = "test-client",
        ["Identity:Admin"] = "Cognito",
        ["Identity:Cognito:Region"] = "ap-southeast-1",
        ["Identity:Cognito:UserPoolId"] = "ap-southeast-1_TestPool1",
    };

    private static Exception? Start(string environment, Dictionary<string, string?> extra)
    {
        using var factory = new Factory(environment, new Dictionary<string, string?>(Production.Concat(extra)));
        return Record.Exception(() => factory.Server);
    }

    [Fact]
    public void Fake_media_storage_outside_development_refuses_to_start()
    {
        var ex = Start("Production", new() { ["Media:Storage"] = "Fake" });
        Assert.Contains("Media:Storage = Fake", ex?.GetBaseException().Message);
    }

    [Fact]
    public void S3_without_bucket_refuses_to_start()
    {
        var ex = Start("Production", new() { ["Media:Storage"] = "S3", ["Media:Region"] = "ap-southeast-1" });
        Assert.Contains("Media:Bucket", ex?.GetBaseException().Message);
    }

    [Fact]
    public void S3_with_bucket_and_region_starts() =>
        Assert.Null(Start("Production", new()
        {
            ["Media:Storage"] = "S3",
            ["Media:Bucket"] = "lovespot-test-media",
            ["Media:Region"] = "ap-southeast-1",
            ["Media:BaseUrl"] = "https://d111.cloudfront.net",
        }));
}
