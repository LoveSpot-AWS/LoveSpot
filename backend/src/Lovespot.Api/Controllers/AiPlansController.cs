using Lovespot.Api.Auth;
using Lovespot.Business.AiPlans;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>
/// AI gợi ý, tạo bản nháp plan (UC-AI-01, 02): Guest dùng được, giới hạn theo IP (BR-AI-01, BR-AI-19); đã đăng nhập thì
/// chỉ Member (Shop: AI_SHOP_NOT_ALLOWED, BR-AI-11), kiểm tra ở lớp Business. Lưu plan vẫn phải đăng nhập (PlansController).
/// </summary>
[ApiController]
[Authorize(Policy = Policies.GuestOrActiveAccount)]
public sealed class AiController(IAiService ai) : ControllerBase
{
    /// <summary>Lượt AI mỗi ngày, đã dùng, còn lại, giờ đặt lại (BR-AI-02); Guest: lượt của IP (BR-AI-19).</summary>
    [HttpGet("api/ai/quota")]
    public Task<AiQuotaDto> Quota(CancellationToken ct) => ai.GetQuotaAsync(ct);

    /// <summary>
    /// AI gợi ý địa điểm (UC-AI-01). Hết lượt: 429 AI_QUOTA_EXCEEDED (Guest: AI_GUEST_QUOTA_EXCEEDED). AI lỗi: 503
    /// AI_UNAVAILABLE, không mất lượt. Guest gửi sở thích trong interests.
    /// </summary>
    [HttpPost("api/ai/place-suggestions")]
    public Task<PlaceSuggestionsDto> SuggestPlaces(PlaceSuggestionRequest request, CancellationToken ct) =>
        ai.SuggestPlacesAsync(request, ct);

    /// <summary>AI tạo bản nháp plan (UC-AI-02); Member lưu bằng POST /api/plans kèm requestId, Guest chỉ xem.</summary>
    [HttpPost("api/ai/plans")]
    public Task<PlanDraftDto> GeneratePlan(PlanGenerationRequest request, CancellationToken ct) =>
        ai.GeneratePlanAsync(request, ct);
}

/// <summary>UC-AI-03 Quản lý plan (BR-AI-06, BR-AI-16, BR-AI-17).</summary>
[ApiController]
[Authorize]
public sealed class PlansController(IPlanService plans) : ControllerBase
{
    [HttpPost("api/plans")]
    public Task<PlanDto> Create(CreatePlanRequest request, CancellationToken ct) => plans.CreateAsync(request, ct);

    /// <summary>scope: mine (plan cá nhân), couple (plan chung); bỏ trống là cả hai.</summary>
    [HttpGet("api/plans")]
    public Task<PageResult<PlanDto>> Mine([FromQuery] ListPlansQuery query, CancellationToken ct) => plans.ListMineAsync(query, ct);

    [HttpGet("api/plans/{id:guid}")]
    public Task<PlanDto> Get(Guid id, CancellationToken ct) => plans.GetAsync(id, ct);

    [HttpPatch("api/plans/{id:guid}")]
    public Task<PlanDto> Update(Guid id, UpdatePlanRequest request, CancellationToken ct) => plans.UpdateAsync(id, request, ct);

    [HttpDelete("api/plans/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await plans.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("api/plans/{id:guid}/items")]
    public Task<PlanDto> AddItem(Guid id, PlanItemRequest request, CancellationToken ct) => plans.AddItemAsync(id, request, ct);

    [HttpPatch("api/plans/{id:guid}/items/{itemId:guid}")]
    public Task<PlanDto> UpdateItem(Guid id, Guid itemId, UpdatePlanItemRequest request, CancellationToken ct) =>
        plans.UpdateItemAsync(id, itemId, request, ct);

    [HttpDelete("api/plans/{id:guid}/items/{itemId:guid}")]
    public Task<PlanDto> DeleteItem(Guid id, Guid itemId, CancellationToken ct) => plans.DeleteItemAsync(id, itemId, ct);

    [HttpPut("api/plans/{id:guid}/items/order")]
    public Task<PlanDto> Reorder(Guid id, ReorderPlanItemsRequest request, CancellationToken ct) =>
        plans.ReorderItemsAsync(id, request, ct);

    /// <summary>Plan đã chia sẻ ở trang cá nhân của một người (BR-AI-16).</summary>
    [HttpGet("api/users/{userId:guid}/plans")]
    public Task<PageResult<PlanDto>> Shared(Guid userId, [FromQuery] PageQuery page, CancellationToken ct) =>
        plans.ListSharedAsync(userId, page, ct);
}
