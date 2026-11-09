using FluentValidation;

namespace Lovespot.Business.Bookings;

/// <param name="ImageUrl">Ảnh đầu tiên của địa điểm (BR-MSG-04).</param>
public sealed record BookingShopDto(
    Guid ShopId, string BusinessName, string? ImageUrl, Guid PlaceId, string PlaceName, string PlaceAddress);

/// <summary>Shop chỉ thấy tên và ảnh của khách; muốn liên hệ thì nhắn tin (BR-MSG-09).</summary>
public sealed record BookingCustomerDto(Guid UserId, string FullName, string? AvatarUrl);

/// <param name="Status">"pending", "confirmed", "rejected", "cancelled", "done", "no_show".</param>
/// <param name="DepositAmount">Mức cọc chốt lúc đặt (VND), 0 khi quán không bật cọc (BR-BKG-03).</param>
/// <param name="DepositNote">
/// Hướng xử lý cọc khi đơn bị hủy, chỉ để hiển thị; Lovespot không thu, giữ hay hoàn cọc (BR-BKG-04):
/// "refundable" (khách hủy khi pending, BR-BKG-07), "forfeited" (khách hủy khi đã confirmed, BR-BKG-08),
/// "by_agreement" (Shop hủy đơn đã confirmed, BR-BKG-15; hoặc hệ thống hủy vì khách và Shop chặn nhau, BR-MAT-29);
/// null khi không có cọc hoặc không thuộc các trường hợp trên.
/// </param>
/// <param name="CancelledBy">"user", "shop", "system" khi đơn cancelled.</param>
/// <param name="CancelReason">Lý do Shop hủy (BR-BKG-14) hoặc từ chối (BR-BKG-18), hoặc lý do khách hủy.</param>
public sealed record BookingDto(
    Guid Id,
    string Status,
    DateTime BookingTime,
    int PartySize,
    string? Note,
    int DepositAmount,
    string? DepositNote,
    BookingShopDto Shop,
    BookingCustomerDto Customer,
    Guid? PlanItemId,
    string? CancelledBy,
    string? CancelReason,
    DateTime? ConfirmedAt,
    DateTime? CancelledAt,
    DateTime CreatedAt);

/// <param name="BookingTime">Giờ hẹn (UTC hoặc có múi giờ).</param>
/// <param name="PlanItemId">Đặt từ một chặng plan (BR-BKG-10).</param>
public sealed record CreateBookingRequest(Guid ShopId, DateTime BookingTime, int PartySize, string? Note, Guid? PlanItemId);

public sealed record CancelBookingRequest(string? Reason);

/// <param name="DepositReceived">Bắt buộc true khi đơn có cọc: Shop xác nhận đã nhận cọc (BR-BKG-05).</param>
public sealed record ConfirmBookingRequest(bool DepositReceived);

public sealed record RejectBookingRequest(string? Reason);

public sealed record ShopCancelBookingRequest(string? Reason);

/// <param name="Status">Một trạng thái đơn; bỏ trống là tất cả.</param>
public sealed record MyBookingsQuery(string? Status = null, int Page = 1, int PageSize = 20);

/// <param name="From">Giờ hẹn từ (gồm); <param name="To">đến (không gồm).</param></param>
public sealed record ShopBookingsQuery(string? Status = null, DateTime? From = null, DateTime? To = null, int Page = 1, int PageSize = 20);

internal static class BookingLimits
{
    public const int PartyMin = 1;
    public const int PartyMax = 50;
    public const int NoteMax = 500;
    public const int ReasonMax = 1000;

    public static readonly string[] Statuses = ["pending", "confirmed", "rejected", "cancelled", "done", "no_show"];
}

public sealed class CreateBookingRequestValidator : AbstractValidator<CreateBookingRequest>
{
    public CreateBookingRequestValidator()
    {
        RuleFor(x => x.ShopId).NotEmpty();
        RuleFor(x => x.BookingTime).NotEmpty();
        RuleFor(x => x.PartySize).InclusiveBetween(BookingLimits.PartyMin, BookingLimits.PartyMax)
            .WithMessage($"Số người từ {BookingLimits.PartyMin} đến {BookingLimits.PartyMax}.");
        RuleFor(x => x.Note).MaximumLength(BookingLimits.NoteMax);
    }
}

public sealed class CancelBookingRequestValidator : AbstractValidator<CancelBookingRequest>
{
    public CancelBookingRequestValidator() => RuleFor(x => x.Reason).MaximumLength(BookingLimits.ReasonMax);
}

public sealed class RejectBookingRequestValidator : AbstractValidator<RejectBookingRequest>
{
    public RejectBookingRequestValidator() => RuleFor(x => x.Reason).MaximumLength(BookingLimits.ReasonMax);
}

public sealed class ShopCancelBookingRequestValidator : AbstractValidator<ShopCancelBookingRequest>
{
    /// <summary>BR-BKG-14: Shop hủy đơn đã xác nhận bắt buộc nhập lý do.</summary>
    public ShopCancelBookingRequestValidator() =>
        RuleFor(x => x.Reason).Must(r => r is not null && r.Trim().Length is >= 1 and <= BookingLimits.ReasonMax)
            .WithMessage("Cần lý do hủy đơn (tối đa 1000 ký tự).");
}

public sealed class MyBookingsQueryValidator : AbstractValidator<MyBookingsQuery>
{
    public MyBookingsQueryValidator()
    {
        RuleFor(x => x.Status).Must(s => s is null || BookingLimits.Statuses.Contains(s)).WithMessage("Trạng thái không hợp lệ.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public sealed class ShopBookingsQueryValidator : AbstractValidator<ShopBookingsQuery>
{
    public ShopBookingsQueryValidator()
    {
        RuleFor(x => x.Status).Must(s => s is null || BookingLimits.Statuses.Contains(s)).WithMessage("Trạng thái không hợp lệ.");
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From is not null && x.To is not null);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}
