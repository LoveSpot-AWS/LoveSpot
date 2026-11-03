using Lovespot.Api.Auth;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

public sealed record MeDto(Guid UserId, string? Role);

/// <summary>Kiểm tra token và phân quyền. Web người dùng dùng /api/me; web quản trị dùng /api/admin/me để biết Staff hay Admin.</summary>
[ApiController]
public sealed class MeController(ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("api/me")]
    [Authorize]
    public MeDto Me() => new(currentUser.UserId!.Value, currentUser.Role);

    [HttpGet("api/admin/me")]
    [Authorize(Policy = Policies.StaffOrAdmin)]
    public MeDto AdminMe() => Me();
}

public sealed record DevTokenRequest(Guid UserId, string Role);

/// <summary>
/// Cấp token thử khi chưa có luồng đăng nhập. Chỉ hoạt động ở môi trường Development; môi trường khác trả 404.
/// Xóa khi UC-ACC-02 Đăng nhập xong.
/// </summary>
[ApiController]
[Route("api/dev")]
[AllowAnonymous]
public sealed class DevTokenController(TokenService tokens, IWebHostEnvironment env) : ControllerBase
{
    [HttpPost("token")]
    public IActionResult Token(DevTokenRequest request)
    {
        if (!env.IsDevelopment())
        {
            return NotFound();
        }

        if (!Roles.All.Contains(request.Role))
        {
            throw new AppException("AUTH_INVALID_ROLE", $"Vai trò phải là một trong: {string.Join(", ", Roles.All)}.");
        }

        return Ok(new { accessToken = tokens.CreateAccessToken(request.UserId, request.Role) });
    }
}
