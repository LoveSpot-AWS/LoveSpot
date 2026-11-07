using Lovespot.Business.Accounts;
using Lovespot.Business.Common;

namespace Lovespot.UnitTests;

public class DeactivationPolicyTests
{
    private static DeactivationFacts Facts(
        bool pendingPayment = false, bool isShop = false, bool shopUpcoming = false, int ownUpcoming = 0, bool agreed = false) =>
        new(pendingPayment, isShop, shopUpcoming, ownUpcoming, agreed);

    [Fact]
    public void BR_ACC_06_allows_when_nothing_blocks() =>
        Assert.Null(DeactivationPolicy.Check(Facts()));

    [Fact]
    public void BR_ACC_06_blocks_pending_payment_even_if_agreed_to_cancel() =>
        Assert.Equal(DeactivationPolicy.PendingPayment, DeactivationPolicy.Check(Facts(pendingPayment: true, agreed: true)));

    [Fact]
    public void BR_ACC_06_blocks_shop_with_upcoming_customer_bookings() =>
        Assert.Equal(DeactivationPolicy.ShopHasUpcomingBookings, DeactivationPolicy.Check(Facts(isShop: true, shopUpcoming: true)));

    [Fact]
    public void BR_ACC_06_member_flag_for_shop_bookings_is_ignored() =>
        Assert.Null(DeactivationPolicy.Check(Facts(isShop: false, shopUpcoming: true)));

    [Fact]
    public void BR_ACC_06_own_upcoming_bookings_need_agreement() =>
        Assert.Equal(DeactivationPolicy.ConfirmCancelBookings, DeactivationPolicy.Check(Facts(ownUpcoming: 2)));

    [Fact]
    public void BR_ACC_06_own_upcoming_bookings_cancelled_when_agreed() =>
        Assert.Null(DeactivationPolicy.Check(Facts(ownUpcoming: 2, agreed: true)));
}

public class VietnamTimeTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Theory]
    [InlineData("2026-11-07T16:59:59Z", "2026-11-07")]
    [InlineData("2026-11-07T17:00:00Z", "2026-11-08")] // 0 giờ ngày 8 theo giờ Việt Nam
    public void Today_uses_UTC_plus_7(string utc, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), VietnamTime.Today(new FixedClock(DateTimeOffset.Parse(utc))));
}
