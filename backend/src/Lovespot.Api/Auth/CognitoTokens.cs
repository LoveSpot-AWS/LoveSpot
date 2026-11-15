using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.Tokens;

namespace Lovespot.Api.Auth;

/// <summary>User pool đọc từ Auth:Authority = https://cognito-idp.{region}.amazonaws.com/{userPoolId}.</summary>
public sealed record CognitoPool(string Region, string UserPoolId);

/// <summary>
/// Kiểm ID token của Amazon Cognito (deploy/cognito-setup.md): chữ ký bằng khóa công khai của pool (JWKS, JwtBearer tự lấy và lưu
/// cache từ {Authority}/.well-known/jwks.json), issuer đúng pool, aud đúng app client, còn hạn, token_use = id.
/// Access token (token_use = access, không có aud) bị từ chối: API chỉ nhận ID token vì cần email trong token.
/// </summary>
public static partial class CognitoTokens
{
    public const string TokenUseClaim = "token_use";

    [GeneratedRegex(@"^https://cognito-idp\.(?<region>[a-z0-9-]+)\.amazonaws\.com/(?<pool>[a-z0-9-]+_[A-Za-z0-9]+)$")]
    private static partial Regex AuthorityPattern();

    /// <summary>Region và pool id từ Authority; null khi Authority không đúng dạng issuer của Cognito.</summary>
    public static CognitoPool? ParsePool(string? authority) =>
        authority is not null && AuthorityPattern().Match(authority) is { Success: true } m
            ? new CognitoPool(m.Groups["region"].Value, m.Groups["pool"].Value)
            : null;

    /// <summary>Tham số kiểm token. Khóa ký do JwtBearer lấy từ JWKS của pool (hoặc test đặt sẵn).</summary>
    public static TokenValidationParameters ValidationParameters(AuthOptions auth) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = auth.Authority,
        ValidateAudience = true,
        ValidAudience = auth.Audience,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        RequireSignedTokens = true,
        ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = JwtClaims.Subject,
        RoleClaimType = JwtClaims.Role,
    };

    /// <summary>Lỗi khi token đã qua chữ ký, issuer, aud, hạn mà không phải ID token; null khi hợp lệ.</summary>
    public static string? TokenUseError(ClaimsPrincipal principal) =>
        principal.FindFirst(TokenUseClaim)?.Value == "id" ? null : "Chỉ nhận ID token của Cognito (token_use = id).";
}
