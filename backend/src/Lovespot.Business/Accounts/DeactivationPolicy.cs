namespace Lovespot.Business.Accounts;

/// <summary>Những gì cần biết để quyết định có cho tự khóa tài khoản không.</summary>
public sealed record DeactivationFacts(
    bool HasPendingPayment,
    bool IsShop,
    bool ShopHasUpcomingCustomerBookings,
    int OwnUpcomingBookings,
    bool AgreedToCancelOwnBookings);

/// <summary>
/// BR-ACC-06: tự khóa bị chặn khi còn thanh toán gói pending; tài khoản Shop bị chặn khi còn đơn của khách sắp tới;
/// có đơn của mình sắp tới thì phải đồng ý hủy hết. "Sắp tới" là đơn pending hoặc confirmed có giờ hẹn sau hiện tại.
/// BR-ACC-09 (xóa tài khoản) dùng cùng điều kiện.
/// </summary>
public static class DeactivationPolicy
{
    public const string PendingPayment = "ACC_PENDING_PAYMENT";
    public const string ShopHasUpcomingBookings = "ACC_SHOP_HAS_UPCOMING_BOOKINGS";
    public const string ConfirmCancelBookings = "ACC_CONFIRM_CANCEL_BOOKINGS";

    /// <summary>Mã lỗi đầu tiên chặn việc tự khóa, hoặc null khi được phép.</summary>
    public static string? Check(DeactivationFacts facts)
    {
        if (facts.HasPendingPayment)
        {
            return PendingPayment;
        }

        if (facts.IsShop && facts.ShopHasUpcomingCustomerBookings)
        {
            return ShopHasUpcomingBookings;
        }

        if (facts.OwnUpcomingBookings > 0 && !facts.AgreedToCancelOwnBookings)
        {
            return ConfirmCancelBookings;
        }

        return null;
    }
}
