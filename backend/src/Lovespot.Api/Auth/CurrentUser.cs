using Lovespot.Business.Common;

namespace Lovespot.Api.Auth;

/// <summary>Đọc người dùng từ JWT. Claim "sub" là user id, "role" là một giá trị trong Roles.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(JwtClaims.Subject)?.Value, out var id) ? id : null;

    public string? Role => accessor.HttpContext?.User.FindFirst(JwtClaims.Role)?.Value;
}

public static class JwtClaims
{
    public const string Subject = "sub";
    public const string Role = "role";
}

public static class Policies
{
    public const string StaffOrAdmin = "StaffOrAdmin";
    public const string AdminOnly = "AdminOnly";
    public const string ShopOnly = "ShopOnly";
}
