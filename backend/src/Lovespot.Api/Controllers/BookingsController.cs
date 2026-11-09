using Lovespot.Api.Auth;
using Lovespot.Business.Bookings;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>Module Bookings, phía khách (UC-BKG-01, UC-BKG-02). Chỉ Member, kiểm tra ở lớp Business (BR-BKG-01).</summary>
[ApiController]
[Authorize]
public sealed class BookingsController(IBookingService bookings) : ControllerBase
{
    /// <summary>Đặt chỗ; mức cọc chốt lúc đặt (BR-BKG-03); đặt từ chặng plan thì gửi planItemId (BR-BKG-10).</summary>
    [HttpPost("api/bookings")]
    public Task<BookingDto> Create(CreateBookingRequest request, CancellationToken ct) => bookings.CreateAsync(request, ct);

    [HttpGet("api/me/bookings")]
    public Task<PageResult<BookingDto>> Mine([FromQuery] MyBookingsQuery query, CancellationToken ct) =>
        bookings.ListMineAsync(query, ct);

    /// <summary>Khách của đơn hoặc chủ quán của đơn xem được.</summary>
    [HttpGet("api/bookings/{id:guid}")]
    public Task<BookingDto> Get(Guid id, CancellationToken ct) => bookings.GetAsync(id, ct);

    /// <summary>Khách hủy trước giờ hẹn (BR-BKG-07, BR-BKG-08).</summary>
    [HttpPost("api/bookings/{id:guid}/cancel")]
    public Task<BookingDto> Cancel(Guid id, CancelBookingRequest request, CancellationToken ct) =>
        bookings.CancelAsync(id, request, ct);
}

/// <summary>Module Bookings, phía Shop (UC-BKG-03..05). Shop đã duyệt.</summary>
[ApiController]
[Route("api/shop/bookings")]
[Authorize(Policy = Policies.ShopOnly)]
public sealed class ShopBookingsController(IBookingService bookings) : ControllerBase
{
    [HttpGet]
    public Task<PageResult<BookingDto>> List([FromQuery] ShopBookingsQuery query, CancellationToken ct) =>
        bookings.ListForShopAsync(query, ct);

    /// <summary>Đơn có cọc thì gửi depositReceived = true (BR-BKG-05).</summary>
    [HttpPost("{id:guid}/confirm")]
    public Task<BookingDto> Confirm(Guid id, ConfirmBookingRequest request, CancellationToken ct) =>
        bookings.ConfirmAsync(id, request, ct);

    /// <summary>Lý do tùy ý, có thì khách thấy (BR-BKG-18).</summary>
    [HttpPost("{id:guid}/reject")]
    public Task<BookingDto> Reject(Guid id, RejectBookingRequest request, CancellationToken ct) =>
        bookings.RejectAsync(id, request, ct);

    /// <summary>Hủy đơn đã xác nhận trước giờ hẹn, bắt buộc lý do (BR-BKG-14).</summary>
    [HttpPost("{id:guid}/cancel")]
    public Task<BookingDto> Cancel(Guid id, ShopCancelBookingRequest request, CancellationToken ct) =>
        bookings.ShopCancelAsync(id, request, ct);

    [HttpPost("{id:guid}/done")]
    public Task<BookingDto> Done(Guid id, CancellationToken ct) => bookings.MarkDoneAsync(id, ct);

    [HttpPost("{id:guid}/no-show")]
    public Task<BookingDto> NoShow(Guid id, CancellationToken ct) => bookings.MarkNoShowAsync(id, ct);
}
