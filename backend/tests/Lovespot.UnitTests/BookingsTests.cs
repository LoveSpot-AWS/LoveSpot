using Lovespot.Business.Bookings;
using Lovespot.DataAccess.Entities;

namespace Lovespot.UnitTests;

public class DepositTests
{
    private static Shop Shop(bool required, DepositType? type, int? amount) => new()
    {
        BusinessName = "Quán",
        LicenseNo = "1",
        DepositRequired = required,
        DepositType = type,
        DepositAmount = amount,
    };

    [Theory]
    [InlineData(false, null, null, 4, 0)]                        // tắt cọc
    [InlineData(true, DepositType.PerBooking, 100000, 4, 100000)] // cố định mỗi đơn
    [InlineData(true, DepositType.PerPerson, 50000, 3, 150000)]   // theo số người
    public void BR_BKG_02_03_deposit_is_fixed_at_booking(bool required, DepositType? type, int? amount, int party, int expected) =>
        Assert.Equal(expected, BookingService.DepositFor(Shop(required, type, amount), party));

    private static Booking Cancelled(BookingCancelledBy by, bool wasConfirmed, int deposit = 100000) => new()
    {
        Status = BookingStatus.Cancelled,
        CancelledBy = by,
        ConfirmedAt = wasConfirmed ? DateTime.UtcNow : null,
        DepositAmount = deposit,
    };

    [Fact]
    public void BR_BKG_07_customer_cancels_pending_is_refundable() =>
        Assert.Equal("refundable", BookingService.DepositNoteFor(Cancelled(BookingCancelledBy.User, wasConfirmed: false)));

    [Fact]
    public void BR_BKG_08_customer_cancels_confirmed_forfeits() =>
        Assert.Equal("forfeited", BookingService.DepositNoteFor(Cancelled(BookingCancelledBy.User, wasConfirmed: true)));

    [Fact]
    public void BR_BKG_15_shop_cancels_confirmed_by_agreement() =>
        Assert.Equal("by_agreement", BookingService.DepositNoteFor(Cancelled(BookingCancelledBy.Shop, wasConfirmed: true)));

    [Fact]
    public void No_deposit_or_system_close_has_no_note()
    {
        Assert.Null(BookingService.DepositNoteFor(Cancelled(BookingCancelledBy.User, wasConfirmed: true, deposit: 0)));
        Assert.Null(BookingService.DepositNoteFor(Cancelled(BookingCancelledBy.System, wasConfirmed: false)));
    }
}

public class BookingValidationTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(50, true)]
    [InlineData(0, false)]
    [InlineData(51, false)]
    public void Party_size_1_to_50(int party, bool valid) =>
        Assert.Equal(valid, new CreateBookingRequestValidator()
            .Validate(new CreateBookingRequest(Guid.NewGuid(), DateTime.UtcNow.AddDays(1), party, null, null)).IsValid);

    [Fact]
    public void Note_at_most_500_chars() =>
        Assert.False(new CreateBookingRequestValidator()
            .Validate(new CreateBookingRequest(Guid.NewGuid(), DateTime.UtcNow.AddDays(1), 2, new string('a', 501), null)).IsValid);

    [Theory]
    [InlineData("Quán mất điện", true)]
    [InlineData("  ", false)]   // BR-BKG-14: Shop hủy đơn đã xác nhận bắt buộc có lý do
    [InlineData(null, false)]
    public void BR_BKG_14_shop_cancel_requires_reason(string? reason, bool valid) =>
        Assert.Equal(valid, new ShopCancelBookingRequestValidator().Validate(new ShopCancelBookingRequest(reason)).IsValid);

    [Fact]
    public void BR_BKG_18_reject_reason_is_optional() =>
        Assert.True(new RejectBookingRequestValidator().Validate(new RejectBookingRequest(null)).IsValid);
}
