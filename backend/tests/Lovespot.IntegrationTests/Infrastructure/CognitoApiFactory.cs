using System.Security.Cryptography;
using Lovespot.Api.BackgroundJobs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Lovespot.IntegrationTests.Infrastructure;

/// <summary>
/// API ở Auth:Mode = Cognito trên cùng database test. Không gọi Cognito thật: khóa công khai của "pool" gán sẵn cho JwtBearer
/// (thay cho JWKS tải từ mạng), token ký bằng khóa riêng của test. Dùng chung database với <see cref="ApiFixture"/>, nên chạy
/// trong <see cref="ApiCollection"/> (sau khi ApiFixture đã dựng schema).
/// </summary>
public sealed class CognitoApiFactory : WebApplicationFactory<Program>
{
    public const string Region = "ap-southeast-1";
    public const string UserPoolId = "ap-southeast-1_TestPool1";
    public const string Authority = $"https://cognito-idp.{Region}.amazonaws.com/{UserPoolId}";
    public const string ClientId = "test-app-client";

    public static readonly RsaSecurityKey PoolKey = new(RSA.Create(2048)) { KeyId = "pool-key" };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", ApiFixture.ConnectionString);
        builder.UseSetting("Auth:Mode", "Cognito");
        builder.UseSetting("Auth:Authority", Authority);
        builder.UseSetting("Auth:Audience", ClientId);
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        builder.ConfigureTestServices(services =>
        {
            foreach (var d in services.Where(d => d.ImplementationType == typeof(ScheduledJobsService)).ToList())
            {
                services.Remove(d);
            }

            // Thay cho tải {Authority}/.well-known/openid-configuration và jwks.json.
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = Authority };
                configuration.SigningKeys.Add(PoolKey);
                o.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            });
        });
    }

    /// <summary>Token như Cognito cấp. Mặc định: ID token hợp lệ của pool và app client, còn 60 phút.</summary>
    public static string Token(
        string sub, string email, string tokenUse = "id", string issuer = Authority, string? audience = ClientId,
        TimeSpan? expiresIn = null, SecurityKey? key = null)
    {
        var expires = DateTime.UtcNow + (expiresIn ?? TimeSpan.FromMinutes(60));
        var claims = new Dictionary<string, object> { ["sub"] = sub, ["token_use"] = tokenUse, ["cognito:username"] = sub };
        if (tokenUse == "id")
        {
            claims["email"] = email;
            claims["email_verified"] = true;
        }
        else
        {
            claims["client_id"] = ClientId;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            IssuedAt = expires.AddMinutes(-70),
            NotBefore = expires.AddMinutes(-70),
            Expires = expires,
            SigningCredentials = new SigningCredentials(key ?? PoolKey, SecurityAlgorithms.RsaSha256),
        });
    }
}
