using System.Security.Claims;
using System.Security.Cryptography;
using Lovespot.Api.Auth;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Lovespot.UnitTests;

/// <summary>Kiểm ID token của Cognito (CognitoTokens): token ký bằng khóa RSA của test, không gọi Cognito.</summary>
public sealed class CognitoTokenTests
{
    private const string Authority = "https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_TestPool1";
    private const string ClientId = "test-client-id";

    private static readonly RsaSecurityKey Key = new(RSA.Create(2048)) { KeyId = "test-key" };
    private static readonly RsaSecurityKey OtherKey = new(RSA.Create(2048)) { KeyId = "test-key" };

    private static readonly AuthOptions Auth = new() { Mode = AuthMode.Cognito, Authority = Authority, Audience = ClientId };

    private static string Token(
        string tokenUse = "id", string issuer = Authority, string? audience = ClientId, TimeSpan? expiresIn = null,
        SecurityKey? key = null)
    {
        var now = DateTime.UtcNow;
        var expires = now + (expiresIn ?? TimeSpan.FromMinutes(60));
        var claims = new Dictionary<string, object> { ["sub"] = "11111111-2222-3333-4444-555555555555", ["token_use"] = tokenUse };
        if (tokenUse == "id")
        {
            claims["email"] = "a@test.lovespot";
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
            SigningCredentials = new SigningCredentials(key ?? Key, SecurityAlgorithms.RsaSha256),
        });
    }

    /// <summary>Như JwtBearer: kiểm chữ ký, issuer, aud, hạn rồi tới token_use. Trả lỗi hoặc null khi nhận.</summary>
    private static async Task<string?> Check(string token)
    {
        var parameters = CognitoTokens.ValidationParameters(Auth);
        parameters.IssuerSigningKey = Key;
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, parameters);
        return result.IsValid
            ? CognitoTokens.TokenUseError(new ClaimsPrincipal(result.ClaimsIdentity))
            : result.Exception?.GetType().Name ?? "invalid";
    }

    [Fact]
    public async Task Id_token_of_the_pool_and_app_client_is_accepted() => Assert.Null(await Check(Token()));

    [Fact]
    public async Task Wrong_issuer_is_rejected() =>
        Assert.Contains("Issuer", await Check(Token(issuer: "https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_OtherPool")));

    [Fact]
    public async Task Wrong_audience_is_rejected() => Assert.Contains("Audience", await Check(Token(audience: "other-client")));

    /// <summary>Access token của Cognito không có aud (chỉ client_id) nên trượt ở bước aud.</summary>
    [Fact]
    public async Task Access_token_without_aud_is_rejected() => Assert.NotNull(await Check(Token(tokenUse: "access", audience: null)));

    /// <summary>Kể cả token có aud đúng, token_use khác "id" vẫn bị từ chối.</summary>
    [Fact]
    public async Task Access_token_with_matching_aud_is_rejected_by_token_use() =>
        Assert.Equal("Chỉ nhận ID token của Cognito (token_use = id).", await Check(Token(tokenUse: "access")));

    [Fact]
    public async Task Expired_token_is_rejected() => Assert.Contains("Expired",await Check(Token(expiresIn: TimeSpan.FromMinutes(-5))));

    [Fact]
    public async Task Token_signed_by_another_key_is_rejected() => Assert.Contains("Signature", await Check(Token(key: OtherKey)));

    [Fact]
    public void Parse_pool_from_authority()
    {
        Assert.Equal(new CognitoPool("ap-southeast-1", "ap-southeast-1_sVj4E2McQ"),
            CognitoTokens.ParsePool("https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_sVj4E2McQ"));
        Assert.Null(CognitoTokens.ParsePool("https://example.com/ap-southeast-1_sVj4E2McQ"));
        Assert.Null(CognitoTokens.ParsePool("https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_sVj4E2McQ/"));
        Assert.Null(CognitoTokens.ParsePool(null));
    }
}
