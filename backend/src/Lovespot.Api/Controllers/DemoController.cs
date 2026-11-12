using System.Security.Cryptography;
using System.Text;
using Lovespot.Api.Auth;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <param name="Email">Email của tài khoản thử; "sub" của token là email viết thường (tài khoản seed staging dùng đúng quy ước này).</param>
/// <param name="AccessCode">Mã truy cập chung của môi trường Staging (Demo__AccessCode).</param>
public sealed record DemoTokenRequest(string? Email, string? AccessCode);

/// <summary>
/// Đăng nhập thử ở Staging khi bật chế độ Demo (xem <see cref="DemoMode"/>). Môi trường khác, hoặc chưa bật Demo: 404.
/// Sai mã truy cập: 401 AUTH_DEMO_CODE_INVALID. Chỉ dùng dữ liệu thử.
/// </summary>
[ApiController]
[Route("api/demo")]
[AllowAnonymous]
public sealed class DemoController(IWebHostEnvironment env, IConfiguration configuration) : ControllerBase
{
    [HttpPost("token")]
    public IActionResult Token(DemoTokenRequest request)
    {
        if (!DemoMode.IsActive(env, configuration) || HttpContext.RequestServices.GetService<IDevTokenIssuer>() is not { } issuer)
        {
            return NotFound();
        }

        var expected = Encoding.UTF8.GetBytes(DemoMode.AccessCode(configuration) ?? string.Empty);
        var given = Encoding.UTF8.GetBytes(request.AccessCode ?? string.Empty);
        if (!CryptographicOperations.FixedTimeEquals(expected, given))
        {
            throw new AppException("AUTH_DEMO_CODE_INVALID", "Mã truy cập không đúng.", 401);
        }

        var email = request.Email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email) || email.Length > 128 || !email.Contains('@'))
        {
            throw new AppException("AUTH_DEMO_EMAIL_INVALID", "Cần email hợp lệ (tối đa 128 ký tự).");
        }

        return Ok(new { accessToken = issuer.Issue(email, email) });
    }

    /// <summary>Web hỏi để biết có dùng đăng nhập Demo và hiện dải "DEMO – dữ liệu thử" không.</summary>
    [HttpGet("status")]
    public DemoStatusDto Status() => new(DemoMode.IsActive(env, configuration));
}

public sealed record DemoStatusDto(bool Enabled);
