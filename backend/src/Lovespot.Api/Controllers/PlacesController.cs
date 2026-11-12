using Lovespot.Api.Auth;
using Lovespot.Business.Common;
using Lovespot.Business.Places;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>
/// UC-PLC-01: Guest xem được (BR-ACC-01); chỉ địa điểm active (BR-PLC-02).
/// Controller mỏng: nhận request, gọi lớp Business, trả DTO. Không chứa quy tắc nghiệp vụ, không chạm dữ liệu.
/// </summary>
[ApiController]
[AllowAnonymous]
public sealed class PlacesController(IPlaceService places) : ControllerBase
{
    /// <summary>Lọc theo danh mục, từ khóa, tag (có tất cả tag đã chọn), khoảng giá, khung bản đồ.</summary>
    [HttpGet("api/places")]
    public Task<PageResult<PlaceSummaryDto>> List([FromQuery] ListPlacesQuery query, CancellationToken ct) =>
        places.ListAsync(query, ct);

    /// <summary>Quán nổi bật ở trang chủ (BR-PLC-20): hoạt động 30 ngày (lượt lưu, review tốt), thiếu thì quán mới cập nhật.</summary>
    [HttpGet("api/places/featured")]
    public Task<IReadOnlyList<PlaceSummaryDto>> Featured([FromQuery] int limit = 8, CancellationToken ct = default) =>
        places.FeaturedAsync(limit, ct);

    [HttpGet("api/places/{id:guid}")]
    public Task<PlaceDetailDto> Get(Guid id, CancellationToken ct) => places.GetAsync(id, ct);

    [HttpGet("api/categories")]
    public Task<IReadOnlyList<CategoryDto>> Categories(CancellationToken ct) => places.GetCategoriesAsync(ct);

    [HttpGet("api/place-tags")]
    public Task<IReadOnlyList<TagDto>> Tags(CancellationToken ct) => places.GetPlaceTagsAsync(ct);
}

/// <summary>UC-PLC-03 Lưu địa điểm (Member) và UC-PLC-04 Đề xuất địa điểm (Member, Shop).</summary>
[ApiController]
[Authorize]
public sealed class MyPlacesController(IPlaceService places, IPlaceProposalService proposals) : ControllerBase
{
    [HttpGet("api/me/saved-places")]
    public Task<PageResult<PlaceSummaryDto>> Saved([FromQuery] PageQuery page, CancellationToken ct) =>
        places.ListSavedAsync(page, ct);

    [HttpPut("api/me/saved-places/{placeId:guid}")]
    public async Task<IActionResult> Save(Guid placeId, CancellationToken ct)
    {
        await places.SaveAsync(placeId, ct);
        return NoContent();
    }

    [HttpDelete("api/me/saved-places/{placeId:guid}")]
    public async Task<IActionResult> Unsave(Guid placeId, CancellationToken ct)
    {
        await places.UnsaveAsync(placeId, ct);
        return NoContent();
    }

    [HttpPost("api/place-proposals")]
    public Task<PlaceProposalDto> Propose(ProposePlaceRequest request, CancellationToken ct) =>
        proposals.ProposeAsync(request, ct);

    /// <summary>Đề xuất của tôi, kèm trạng thái và lý do từ chối (BR-PLC-02, BR-PLC-10).</summary>
    [HttpGet("api/me/place-proposals")]
    public Task<PageResult<PlaceProposalDto>> MyProposals([FromQuery] PageQuery page, CancellationToken ct) =>
        proposals.ListMineAsync(page, ct);
}

/// <summary>UC-PLC-05 Duyệt địa điểm đề xuất: Staff, Admin kế thừa (BR-ADM-01).</summary>
[ApiController]
[Route("api/admin/place-proposals")]
[Authorize(Policy = Policies.StaffOrAdmin)]
public sealed class AdminPlaceProposalsController(IPlaceProposalService proposals) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<PlaceProposalDto>> Pending([FromQuery] PageQuery page, CancellationToken ct) =>
        proposals.ListPendingAsync(page, ct);

    [HttpPost("{id:guid}/approve")]
    public Task<PlaceProposalDto> Approve(Guid id, CancellationToken ct) => proposals.ApproveAsync(id, ct);

    [HttpPost("{id:guid}/reject")]
    public Task<PlaceProposalDto> Reject(Guid id, RejectRequest request, CancellationToken ct) =>
        proposals.RejectAsync(id, request, ct);
}

/// <summary>Đăng ký Shop hai bước (BR-PLC-11) và cấu hình cọc (UC-PLC-08).</summary>
[ApiController]
[Route("api/shop")]
public sealed class ShopController(IShopService shops) : ControllerBase
{
    /// <summary>Bước 1: tạo tài khoản Shop cho người vừa đăng nhập, chưa có tài khoản.</summary>
    [HttpPost("account")]
    [Authorize(Policy = Policies.SignedIn)]
    public Task<ShopAccountDto> CreateAccount(CreateShopAccountRequest request, CancellationToken ct) =>
        shops.CreateAccountAsync(request, ct);

    /// <summary>Bước 2: nhận quản lý một địa điểm có sẵn (UC-PLC-06).</summary>
    [HttpPost("registration")]
    [Authorize(Policy = Policies.ShopOnly)]
    public Task<ShopDto> Register(RegisterShopRequest request, CancellationToken ct) => shops.RegisterAsync(request, ct);

    /// <summary>Nộp lại đơn bị từ chối, được đổi địa điểm.</summary>
    [HttpPut("registration")]
    [Authorize(Policy = Policies.ShopOnly)]
    public Task<ShopDto> Resubmit(RegisterShopRequest request, CancellationToken ct) => shops.ResubmitAsync(request, ct);

    [HttpGet]
    [Authorize(Policy = Policies.ShopOnly)]
    public Task<ShopDto> Mine(CancellationToken ct) => shops.GetMineAsync(ct);

    [HttpPut("deposit")]
    [Authorize(Policy = Policies.ShopOnly)]
    public Task<ShopDto> Deposit(UpdateDepositRequest request, CancellationToken ct) =>
        shops.UpdateDepositAsync(request, ct);

    /// <summary>BR-PLC-15, BR-PLC-16: thông tin quán của mình, kể cả khi địa điểm đang bị ẩn.</summary>
    [HttpGet("place")]
    [Authorize(Policy = Policies.ShopOnly)]
    public Task<AdminPlaceDto> Place([FromServices] IPlaceEditService placeEdits, CancellationToken ct) =>
        placeEdits.GetMyShopPlaceAsync(ct);

    /// <summary>BR-PLC-15: Shop đã duyệt sửa giờ mở cửa, số điện thoại, ảnh của quán mình.</summary>
    [HttpPatch("place")]
    [Authorize(Policy = Policies.ShopOnly)]
    public Task<AdminPlaceDto> UpdatePlace(
        UpdateShopPlaceRequest request, [FromServices] IPlaceEditService placeEdits, CancellationToken ct) =>
        placeEdits.UpdateMyShopPlaceAsync(request, ct);
}

/// <summary>UC-PLC-07 Duyệt Shop: chỉ Admin (BR-PLC-03, BR-ADM-01).</summary>
[ApiController]
[Route("api/admin/shops")]
[Authorize(Policy = Policies.AdminOnly)]
public sealed class AdminShopsController(IShopService shops) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<AdminShopDto>> List([FromQuery] ListShopsQuery query, CancellationToken ct) =>
        shops.ListAsync(query, ct);

    [HttpPost("{id:guid}/approve")]
    public Task<AdminShopDto> Approve(Guid id, CancellationToken ct) => shops.ApproveAsync(id, ct);

    [HttpPost("{id:guid}/reject")]
    public Task<AdminShopDto> Reject(Guid id, RejectRequest request, CancellationToken ct) =>
        shops.RejectAsync(id, request, ct);
}
