using Lovespot.Api.Auth;
using Microsoft.Extensions.Configuration;

namespace Lovespot.UnitTests;

/// <summary>
/// Staging chạy qua nhiều địa chỉ cùng lúc (sslip.io và CloudFront, docs/deploy-staging.md mục 14): CORS gộp Cors:AllowedOrigins
/// (PUBLIC_URL) với Cors:PublicOrigins (PUBLIC_ORIGINS, phân cách dấu phẩy), bỏ trùng, và báo lỗi khi giá trị không phải origin.
/// </summary>
public class CorsOriginsTests
{
    private static IConfiguration Config(string? allowed0 = null, string? publicOrigins = null)
    {
        var values = new Dictionary<string, string?>();
        if (allowed0 is not null) values[$"{CorsOrigins.AllowedOriginsKey}:0"] = allowed0;
        if (publicOrigins is not null) values[CorsOrigins.PublicOriginsKey] = publicOrigins;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void Merges_public_url_and_comma_separated_list_without_duplicates()
    {
        var origins = CorsOrigins.Read(Config(
            "https://18.138.17.19.sslip.io",
            " https://18.138.17.19.sslip.io , https://d111abc.cloudfront.net,,"));
        Assert.Equal(["https://18.138.17.19.sslip.io", "https://d111abc.cloudfront.net"], origins);
    }

    [Fact]
    public void Empty_when_nothing_configured() => Assert.Empty(CorsOrigins.Read(Config()));

    [Fact]
    public void Only_list_when_public_url_missing() =>
        Assert.Equal(["https://d111abc.cloudfront.net"], CorsOrigins.Read(Config(publicOrigins: "https://d111abc.cloudfront.net")));

    [Theory]
    [InlineData("https://d111abc.cloudfront.net/")]       // dấu / ở cuối: trình duyệt gửi Origin không có dấu /
    [InlineData("https://d111abc.cloudfront.net/admin")]  // có đường dẫn
    [InlineData("d111abc.cloudfront.net")]                // thiếu scheme
    [InlineData("ftp://d111abc.cloudfront.net")]
    public void Rejects_values_that_are_not_origins(string bad) =>
        Assert.Throws<InvalidOperationException>(() => CorsOrigins.Read(Config(publicOrigins: $"https://ok.example,{bad}")));
}
