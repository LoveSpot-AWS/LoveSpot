using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Lovespot.Api.Auth;

/// <summary>
/// Cấp token thử giống token của Cognito (chỉ có sub, email, email_verified), để code còn lại không phân biệt
/// token dev hay token thật. Chỉ được đăng ký khi môi trường là Development và Auth:Mode = Dev.
/// </summary>
public interface IDevTokenIssuer
{
    string Issue(string subject, string email);
}

public sealed class DevTokenIssuer(IOptions<AuthOptions> options) : IDevTokenIssuer
{
    public string Issue(string subject, string email)
    {
        var dev = options.Value.Dev;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = dev.Issuer,
            Audience = dev.Audience,
            Expires = DateTime.UtcNow.AddMinutes(dev.TokenMinutes),
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtClaims.Subject, subject),
                new Claim(JwtClaims.Email, email),
                new Claim(JwtClaims.EmailVerified, "true", ClaimValueTypes.Boolean),
            ]),
            SigningCredentials = new SigningCredentials(dev.CreateKey(), SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
