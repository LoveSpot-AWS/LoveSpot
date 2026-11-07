using Lovespot.Business.Common;
using Lovespot.Business.Relationships;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

// Module Relationships (UC-MAT). Tài khoản phải active; vai trò (Member, Shop) kiểm tra ở lớp Business.

/// <summary>UC-MAT-01 Ghép đôi, UC-MAT-02 Match.</summary>
[ApiController]
[Authorize]
public sealed class MatchingController(IMatchingService matching) : ControllerBase
{
    /// <summary>Mỗi lần 20 hồ sơ gợi ý; Member active, nhiều sở thích chung trước (BR-MAT-26).</summary>
    [HttpGet("api/matching/suggestions")]
    public Task<IReadOnlyList<UserCardDto>> Suggestions(CancellationToken ct) => matching.GetSuggestionsAsync(ct);

    /// <summary>Thích hoặc bỏ qua; hai người cùng thích thì tạo match (BR-MAT-03).</summary>
    [HttpPost("api/matching/swipes")]
    public Task<SwipeResultDto> Swipe(SwipeRequest request, CancellationToken ct) => matching.SwipeAsync(request, ct);

    [HttpGet("api/matches")]
    public Task<PageResult<MatchDto>> Matches([FromQuery] PageQuery page, CancellationToken ct) =>
        matching.ListMatchesAsync(page, ct);

    /// <summary>Hủy match (BR-MAT-18, BR-MAT-19).</summary>
    [HttpDelete("api/matches/{id:guid}")]
    public async Task<IActionResult> Unmatch(Guid id, CancellationToken ct)
    {
        await matching.UnmatchAsync(id, ct);
        return NoContent();
    }
}

/// <summary>Couple: lời mời và Couple đang active.</summary>
[ApiController]
[Authorize]
public sealed class CouplesController(ICoupleService couples) : ControllerBase
{
    [HttpGet("api/couples/invitations")]
    public Task<CoupleInvitationsDto> Invitations(CancellationToken ct) => couples.ListInvitationsAsync(ct);

    [HttpPost("api/couples/invitations")]
    public Task<CoupleInvitationDto> Invite(UserTargetRequest request, CancellationToken ct) =>
        couples.InviteAsync(request, ct);

    [HttpPost("api/couples/invitations/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        await couples.CancelInvitationAsync(id, ct);
        return NoContent();
    }

    [HttpPost("api/couples/invitations/{id:guid}/decline")]
    public async Task<IActionResult> Decline(Guid id, CancellationToken ct)
    {
        await couples.DeclineInvitationAsync(id, ct);
        return NoContent();
    }

    [HttpPost("api/couples/invitations/{id:guid}/accept")]
    public Task<CoupleDto> Accept(Guid id, CancellationToken ct) => couples.AcceptInvitationAsync(id, ct);

    [HttpGet("api/couple")]
    public Task<CoupleDto> Mine(CancellationToken ct) => couples.GetMineAsync(ct);

    /// <summary>Bật hoặc tắt phần công khai của tôi; Couple hiện khi cả hai cùng bật (BR-MAT-05).</summary>
    [HttpPatch("api/couple")]
    public Task<CoupleDto> SetPublic(SetCouplePublicRequest request, CancellationToken ct) =>
        couples.SetPublicAsync(request, ct);

    [HttpPost("api/couple/end")]
    public async Task<IActionResult> End(CancellationToken ct)
    {
        await couples.EndAsync(ct);
        return NoContent();
    }
}

/// <summary>Kết nối (BR-MAT-07, BR-MAT-09, BR-MAT-21, BR-MAT-22).</summary>
[ApiController]
[Route("api/connections")]
[Authorize]
public sealed class ConnectionsController(IConnectionService connections) : ControllerBase
{
    [HttpPost]
    public Task<ConnectionDto> Send(UserTargetRequest request, CancellationToken ct) => connections.SendAsync(request, ct);

    /// <summary>type: accepted (mặc định), incoming, outgoing.</summary>
    [HttpGet]
    public Task<PageResult<ConnectionDto>> List([FromQuery] ListConnectionsQuery query, CancellationToken ct) =>
        connections.ListAsync(query, ct);

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        await connections.CancelAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/decline")]
    public async Task<IActionResult> Decline(Guid id, CancellationToken ct)
    {
        await connections.DeclineAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/accept")]
    public Task<ConnectionDto> Accept(Guid id, CancellationToken ct) => connections.AcceptAsync(id, ct);

    [HttpPost("{id:guid}/remove")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        await connections.RemoveAsync(id, ct);
        return NoContent();
    }
}

/// <summary>Follow người dùng, trang Shop (BR-MAT-08, BR-MAT-28). Gọi lại không lỗi.</summary>
[ApiController]
[Authorize]
public sealed class FollowsController(IFollowService follows) : ControllerBase
{
    [HttpPut("api/follows/users/{userId:guid}")]
    public async Task<IActionResult> FollowUser(Guid userId, CancellationToken ct)
    {
        await follows.FollowUserAsync(userId, ct);
        return NoContent();
    }

    [HttpDelete("api/follows/users/{userId:guid}")]
    public async Task<IActionResult> UnfollowUser(Guid userId, CancellationToken ct)
    {
        await follows.UnfollowUserAsync(userId, ct);
        return NoContent();
    }

    [HttpPut("api/follows/shops/{shopId:guid}")]
    public async Task<IActionResult> FollowShop(Guid shopId, CancellationToken ct)
    {
        await follows.FollowShopAsync(shopId, ct);
        return NoContent();
    }

    [HttpDelete("api/follows/shops/{shopId:guid}")]
    public async Task<IActionResult> UnfollowShop(Guid shopId, CancellationToken ct)
    {
        await follows.UnfollowShopAsync(shopId, ct);
        return NoContent();
    }

    [HttpGet("api/me/following/users")]
    public Task<PageResult<FollowedUserDto>> FollowingUsers([FromQuery] PageQuery page, CancellationToken ct) =>
        follows.ListFollowedUsersAsync(page, ct);

    [HttpGet("api/me/following/shops")]
    public Task<PageResult<FollowedShopDto>> FollowingShops([FromQuery] PageQuery page, CancellationToken ct) =>
        follows.ListFollowedShopsAsync(page, ct);

    /// <summary>Member: người follow tôi. Shop: người follow trang Shop của tôi.</summary>
    [HttpGet("api/me/followers")]
    public Task<PageResult<FollowedUserDto>> Followers([FromQuery] PageQuery page, CancellationToken ct) =>
        follows.ListFollowersAsync(page, ct);
}

/// <summary>Chặn (BR-MAT-10, BR-MAT-11, BR-MAT-23, BR-MAT-24): Member và Shop.</summary>
[ApiController]
[Route("api/blocks")]
[Authorize]
public sealed class BlocksController(IBlockService blocks) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<BlockedUserDto>> List([FromQuery] PageQuery page, CancellationToken ct) =>
        blocks.ListAsync(page, ct);

    [HttpPut("{userId:guid}")]
    public async Task<IActionResult> Block(Guid userId, CancellationToken ct)
    {
        await blocks.BlockAsync(userId, ct);
        return NoContent();
    }

    [HttpDelete("{userId:guid}")]
    public async Task<IActionResult> Unblock(Guid userId, CancellationToken ct)
    {
        await blocks.UnblockAsync(userId, ct);
        return NoContent();
    }
}

/// <summary>UC-MAT-12 Tìm người dùng; xem hồ sơ qua link, mã QR (BR-MAT-25, BR-MAT-27).</summary>
[ApiController]
[Authorize]
public sealed class UsersController(IUserDirectoryService directory) : ControllerBase
{
    [HttpGet("api/users/search")]
    public Task<PageResult<UserCardDto>> Search([FromQuery] SearchUsersQuery query, CancellationToken ct) =>
        directory.SearchAsync(query, ct);

    [HttpGet("api/users/{id:guid}")]
    public Task<UserProfileDto> Profile(Guid id, CancellationToken ct) => directory.GetProfileAsync(id, ct);
}
