using Lovespot.Api.Auth;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <param name="Sub">Đóng vai claim "sub" của Cognito; users.cognito_sub. Tài khoản seed: dev-admin, dev-staff.</param>
public sealed record DevTokenRequest(string Sub, string Email);

/// <summary>
/// Cấp token thử khi chưa gắn Cognito. Chỉ có khi môi trường là Development và Auth:Mode = Dev;
/// trường hợp khác IDevTokenIssuer không được đăng ký và endpoint trả 404.
/// Token chỉ mang sub và email: vai trò, trạng thái đọc từ bảng users như với token thật.
/// </summary>
[ApiController]
[Route("api/dev")]
[AllowAnonymous]
public sealed class DevTokenController(IWebHostEnvironment env) : ControllerBase
{
    [HttpPost("token")]
    public IActionResult Token(DevTokenRequest request)
    {
        // Staging bật Demo đăng nhập qua POST /api/demo/token (cần mã truy cập), không dùng endpoint này.
        if (!env.IsDevelopment() || HttpContext.RequestServices.GetService<IDevTokenIssuer>() is not { } issuer)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Sub) || request.Sub.Length > 128 || string.IsNullOrWhiteSpace(request.Email))
        {
            throw new AppException("AUTH_DEV_TOKEN_INVALID", "Cần sub (tối đa 128 ký tự) và email.");
        }

        return Ok(new { accessToken = issuer.Issue(request.Sub.Trim(), request.Email.Trim()) });
    }
}
