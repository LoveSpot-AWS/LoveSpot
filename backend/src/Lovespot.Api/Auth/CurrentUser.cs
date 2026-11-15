using System.Security.Claims;
using Lovespot.Business.Common;

namespace Lovespot.Api.Auth;

/// <summary>
/// Claim trong token (sub, email, email_verified, giống Cognito) và claim do API tự thêm sau khi tra bảng users
/// (tiền tố "lovespot:"). Claim "lovespot:*" có sẵn trong token bị bỏ đi, nên token không tự khai vai trò được.
/// </summary>
public static class JwtClaims
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string EmailVerified = "email_verified";

    public const string UserId = "lovespot:uid";
    public const string Role = "lovespot:role";
    public const string Status = "lovespot:status";

    /// <summary>"true" khi phải đồng ý phiên bản chính sách mới (BR-ADM-15).</summary>
    public const string ConsentRequired = "lovespot:consent_required";

    public static readonly string[] Internal = [UserId, Role, Status, ConsentRequired];
}

/// <summary>
/// Chính sách phân quyền. [Authorize] không ghi policy nghĩa là cần tài khoản active.
/// </summary>
public static class Policies
{
    /// <summary>Chỉ cần token hợp lệ, chưa cần dòng users: đăng nhập, hoàn tất hồ sơ lần đầu.</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>Có tài khoản, kể cả đang bị khóa (BR-MOD-09): xem hồ sơ của mình, kháng nghị. Tự khóa thì không.</summary>
    public const string AccountReadable = "AccountReadable";

    /// <summary>
    /// Như <see cref="AccountReadable"/> nhưng không đòi đã đồng ý chính sách mới (BR-ADM-15): GET /api/me và
    /// API đồng ý chính sách. Mọi policy khác đều đòi đã đồng ý.
    /// </summary>
    public const string AccountReadableConsentPending = "AccountReadableConsentPending";

    public const string StaffOrAdmin = "StaffOrAdmin";
    public const string AdminOnly = "AdminOnly";
    public const string ShopOnly = "ShopOnly";

    /// <summary>
    /// AI cho cả Guest (BR-AI-01, BR-AI-19): không gửi token thì là Guest; gửi token thì phải hợp lệ (sai, hết hạn: 401)
    /// và tài khoản active đã đồng ý chính sách như policy mặc định.
    /// </summary>
    public const string GuestOrActiveAccount = "GuestOrActiveAccount";
}

/// <summary>Đọc người dùng từ claim mà AccountContextMiddleware đã thêm.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirst(JwtClaims.UserId)?.Value, out var id) ? id : null;

    public string? Role => Principal?.FindFirst(JwtClaims.Role)?.Value;

    public string? Status => Principal?.FindFirst(JwtClaims.Status)?.Value;
}

/// <summary>
/// Danh tính lấy từ claim của token dev hoặc ID token của Cognito (có sẵn email, email_verified; không gọi /oauth2/userInfo).
/// Access token của Cognito bị từ chối ở bước xác thực (CognitoTokens).
/// </summary>
public sealed class TokenClaimsIdentityProvider(IHttpContextAccessor accessor) : IExternalIdentityProvider
{
    public Task<ExternalIdentity?> GetAsync(CancellationToken ct)
    {
        var principal = accessor.HttpContext?.User;
        var subject = principal?.FindFirst(JwtClaims.Subject)?.Value;
        if (principal?.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(subject))
        {
            return Task.FromResult<ExternalIdentity?>(null);
        }

        var email = principal.FindFirst(JwtClaims.Email)?.Value;
        var verified = string.Equals(principal.FindFirst(JwtClaims.EmailVerified)?.Value, "true", StringComparison.OrdinalIgnoreCase);
        return Task.FromResult<ExternalIdentity?>(new ExternalIdentity(subject, email, verified));
    }
}
