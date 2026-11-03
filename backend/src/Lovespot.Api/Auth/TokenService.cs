using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Lovespot.Api.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;

    /// <summary>Ít nhất 32 ký tự. Trên AWS lấy từ Secrets Manager, không để trong appsettings.</summary>
    public string SigningKey { get; init; } = string.Empty;

    public int AccessTokenMinutes { get; init; } = 15;

    public SymmetricSecurityKey CreateKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}

/// <summary>
/// Cấp access token. Refresh token, đăng nhập email/mật khẩu và Google, Facebook
/// thuộc module Accounts (UC-ACC-02), chưa cài đặt.
/// </summary>
public sealed class TokenService(IOptions<JwtOptions> options)
{
    /// <param name="role">Một giá trị trong Lovespot.Business.Common.Roles.</param>
    public string CreateAccessToken(Guid userId, string role)
    {
        var jwt = options.Value;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Expires = DateTime.UtcNow.AddMinutes(jwt.AccessTokenMinutes),
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(JwtClaims.Subject, userId.ToString()),
                new Claim(JwtClaims.Role, role),
            }),
            SigningCredentials = new SigningCredentials(jwt.CreateKey(), SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
