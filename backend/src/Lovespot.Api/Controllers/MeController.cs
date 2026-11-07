using Lovespot.Api.Auth;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

public sealed record MeDto(Guid UserId, string? Role, string? Status);

/// <summary>Web quản trị dùng /api/admin/me để biết người đăng nhập là Staff hay Admin.</summary>
[ApiController]
public sealed class MeController(ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("api/me")]
    [Authorize(Policy = Policies.AccountReadable)]
    public MeDto Me() => new(currentUser.UserId!.Value, currentUser.Role, currentUser.Status);

    [HttpGet("api/admin/me")]
    [Authorize(Policy = Policies.StaffOrAdmin)]
    public MeDto AdminMe() => Me();
}
