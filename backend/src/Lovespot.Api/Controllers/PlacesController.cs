using Lovespot.Business.Common;
using Lovespot.Business.Places;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>
/// UC-PLC-01: Guest xem được (BR-ACC-01).
/// Controller mỏng: nhận request, gọi lớp Business, trả DTO. Không chứa quy tắc nghiệp vụ, không chạm dữ liệu.
/// </summary>
[ApiController]
[Route("api/places")]
[AllowAnonymous]
public sealed class PlacesController(IPlaceService places) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<PlaceSummaryDto>> List([FromQuery] ListPlacesQuery query, CancellationToken ct) =>
        places.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<PlaceDetailDto> Get(Guid id, CancellationToken ct) =>
        places.GetAsync(id, ct);
}
