using Lovespot.Api.Auth;
using Lovespot.Business.Accounts;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

public sealed record AdminMeDto(Guid UserId, string? Role, string? Status);

/// <summary>
/// Tài khoản của người đang đăng nhập (module Accounts).
/// Tự khóa thì chỉ gọi được sign-in (BR-ACC-08); bị khóa thì gọi được sign-in và GET /api/me (BR-MOD-09).
/// </summary>
[ApiController]
public sealed class MeController(IAccountService accounts, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Web gọi ngay sau mỗi lần đăng nhập; mở lại tài khoản tự khóa.</summary>
    [HttpPost("api/me/sign-in")]
    [Authorize(Policy = Policies.SignedIn)]
    public Task<SignInResultDto> SignIn(CancellationToken ct) => accounts.SignInAsync(ct);

    /// <summary>Hoàn tất hồ sơ lần đầu, tạo tài khoản Member.</summary>
    [HttpPost("api/me/profile")]
    [Authorize(Policy = Policies.SignedIn)]
    public Task<AccountDto> CompleteProfile(CompleteProfileRequest request, CancellationToken ct) =>
        accounts.CompleteProfileAsync(request, ct);

    [HttpGet("api/me")]
    [Authorize(Policy = Policies.AccountReadableConsentPending)]
    public Task<AccountDto> Me(CancellationToken ct) => accounts.GetMeAsync(ct);

    /// <summary>Đồng ý phiên bản chính sách hiện hành (BR-ACC-02, BR-ADM-15).</summary>
    [HttpPost("api/me/consents")]
    [Authorize(Policy = Policies.AccountReadableConsentPending)]
    public Task<ConsentDto> Consent(ConsentRequest request, CancellationToken ct) => accounts.ConsentAsync(request, ct);

    /// <summary>Rút lại đồng ý (UC-ACC-05, BR-ACC-17): tài khoản bị chặn và ẩn tới khi đồng ý lại hoặc xóa tài khoản.</summary>
    [HttpPost("api/me/consents/revoke")]
    [Authorize(Policy = Policies.AccountReadableConsentPending)]
    public async Task<IActionResult> RevokeConsent(CancellationToken ct)
    {
        await accounts.RevokeConsentAsync(ct);
        return NoContent();
    }

    /// <summary>Xóa tài khoản (UC-ACC-07, BR-ACC-09); gọi được cả khi chưa đồng ý chính sách (BR-ACC-17).</summary>
    [HttpPost("api/me/delete")]
    [Authorize(Policy = Policies.AccountReadableConsentPending)]
    public Task<DeleteAccountResultDto> Delete(DeleteAccountRequest request, CancellationToken ct) =>
        accounts.DeleteAsync(request, ct);

    [HttpPatch("api/me/profile")]
    [Authorize]
    public Task<AccountDto> UpdateProfile(UpdateProfileRequest request, CancellationToken ct) =>
        accounts.UpdateProfileAsync(request, ct);

    [HttpPost("api/me/deactivate")]
    [Authorize]
    public Task<DeactivateResultDto> Deactivate(DeactivateRequest request, CancellationToken ct) =>
        accounts.DeactivateAsync(request, ct);

    /// <summary>Web quản trị dùng để biết người đăng nhập là Staff hay Admin.</summary>
    [HttpGet("api/admin/me")]
    [Authorize(Policy = Policies.StaffOrAdmin)]
    public AdminMeDto AdminMe() => new(currentUser.UserId!.Value, currentUser.Role, currentUser.Status);
}

/// <summary>Danh mục để khai hồ sơ; Guest xem được.</summary>
[ApiController]
[AllowAnonymous]
public sealed class AccountCatalogController(IAccountService accounts) : ControllerBase
{
    [HttpGet("api/genders")]
    public Task<IReadOnlyList<GenderDto>> Genders(CancellationToken ct) => accounts.GetGendersAsync(ct);

    [HttpGet("api/interests")]
    public Task<IReadOnlyList<InterestDto>> Interests(CancellationToken ct) => accounts.GetInterestsAsync(ct);

    /// <summary>Phiên bản và URL văn bản điều khoản, chính sách dữ liệu hiện hành (BR-ACC-02).</summary>
    [HttpGet("api/policy")]
    public Task<PolicyDto> Policy(CancellationToken ct) => accounts.GetPolicyAsync(ct);
}
