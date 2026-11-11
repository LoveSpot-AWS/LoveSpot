using System.Security.Claims;
using Lovespot.Business.Common;

namespace Lovespot.Api.Auth;

/// <summary>
/// Chạy sau UseAuthentication: tra bảng users theo claim "sub" rồi gắn id, vai trò, trạng thái vào người dùng
/// của request. Token chỉ chứng minh danh tính; quyền luôn lấy từ cơ sở dữ liệu ở mỗi request.
/// </summary>
public sealed class AccountContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IAccountContextResolver resolver)
    {
        if (context.User.Identity is ClaimsIdentity { IsAuthenticated: true } identity)
        {
            foreach (var claim in identity.Claims.Where(c => JwtClaims.Internal.Contains(c.Type)).ToList())
            {
                identity.RemoveClaim(claim);
            }

            var subject = identity.FindFirst(JwtClaims.Subject)?.Value;
            if (!string.IsNullOrEmpty(subject)
                && await resolver.FindAsync(subject, context.RequestAborted) is { } account)
            {
                identity.AddClaim(new Claim(JwtClaims.UserId, account.UserId.ToString()));
                identity.AddClaim(new Claim(JwtClaims.Role, account.Role));
                identity.AddClaim(new Claim(JwtClaims.Status, account.Status));
                if (account.ConsentRequired)
                {
                    identity.AddClaim(new Claim(JwtClaims.ConsentRequired, "true"));
                }
            }
        }

        await next(context);
    }
}
