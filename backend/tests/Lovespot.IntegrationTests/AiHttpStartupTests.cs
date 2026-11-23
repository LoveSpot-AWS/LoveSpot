using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Lovespot.IntegrationTests;

/// <summary>Cấu hình Ai:Client = Http sai thì API từ chối khởi động, không đợi tới lần người dùng gọi AI.</summary>
public sealed class AiHttpStartupTests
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

    private static Exception? Start(string environment, IReadOnlyDictionary<string, string?> settings)
    {
        using var factory = new Factory(environment, settings);
        return Record.Exception(() => factory.Server);
    }

    [Fact]
    public void Http_client_without_base_url_refuses_to_start()
    {
        var ex = Start("Development", new Dictionary<string, string?> { ["Ai:Client"] = "Http", ["Ai:BaseUrl"] = "" });
        Assert.Contains("Ai:BaseUrl", ex?.GetBaseException().Message);
    }

    /// <summary>Ngoài Development, AI_service chỉ nhận request có khóa nội bộ nên thiếu Ai:ApiKey thì không khởi động.</summary>
    [Fact]
    public void Http_client_without_api_key_outside_development_refuses_to_start()
    {
        var ex = Start("Production", new Dictionary<string, string?>
        {
            ["Ai:Client"] = "Http",
            ["Ai:BaseUrl"] = "http://ai-service:8000/",
            ["Ai:ApiKey"] = "",
            ["Auth:Mode"] = "Cognito",
            ["Auth:Authority"] = "https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_TestPool1",
            ["Auth:Audience"] = "test-client",
            ["Identity:Admin"] = "Cognito",
            ["Identity:Cognito:Region"] = "ap-southeast-1",
            ["Identity:Cognito:UserPoolId"] = "ap-southeast-1_TestPool1",
        });
        Assert.Contains("Ai:ApiKey", ex?.GetBaseException().Message);
    }
}
