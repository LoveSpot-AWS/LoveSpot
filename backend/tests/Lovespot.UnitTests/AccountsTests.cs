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

public class AccountDeletionTests
{
    [Fact]
    public void BR_ACC_09_personal_data_anonymized_and_soft_deleted()
    {
        var user = new Lovespot.DataAccess.Entities.User
        {
            CognitoSub = "sub-1", Email = "a@x.vn", FullName = "Nguyễn A", Phone = "+84901234567", Bio = "bio",
            AvatarUrl = "https://x/a.jpg", GenderId = 1, BirthDate = new DateOnly(2000, 1, 1),
            EmailVerifiedAt = DateTime.UtcNow, PhoneVerifiedAt = DateTime.UtcNow,
            Role = Lovespot.DataAccess.Entities.UserRole.Member, Status = Lovespot.DataAccess.Entities.UserStatus.Suspended,
        };
        var now = new DateTime(2026, 11, 11, 0, 0, 0, DateTimeKind.Utc);
        AccountAnonymizer.Anonymize(user, now);

        Assert.Equal(now, user.DeletedAt);
        Assert.Equal(AccountAnonymizer.DeletedName, user.FullName);
        Assert.DoesNotContain("a@x.vn", user.Email);
        Assert.DoesNotContain("sub-1", user.CognitoSub);
        Assert.Null(user.Phone);
        Assert.Null(user.Bio);
        Assert.Null(user.AvatarUrl);
        // Member: tạm giữ giới tính, ngày sinh vì ck_users_member_profile (chờ duyệt đổi CHECK).
        Assert.Equal(1, user.GenderId);
        Assert.Null(user.EmailVerifiedAt);
        Assert.Null(user.PhoneVerifiedAt);
        // Vai trò, trạng thái giữ nguyên: lịch sử xử phạt vẫn trỏ tới dòng này.
        Assert.Equal(Lovespot.DataAccess.Entities.UserStatus.Suspended, user.Status);
    }

    [Fact]
    public void BR_ACC_09_anonymized_email_and_subject_are_unique_per_user()
    {
        var a = new Lovespot.DataAccess.Entities.User { CognitoSub = "s", Email = "e@x", FullName = "N" };
        var b = new Lovespot.DataAccess.Entities.User { CognitoSub = "s", Email = "e@x", FullName = "N" };
        AccountAnonymizer.Anonymize(a, DateTime.UtcNow);
        AccountAnonymizer.Anonymize(b, DateTime.UtcNow);
        Assert.NotEqual(a.Email, b.Email);
        Assert.NotEqual(a.CognitoSub, b.CognitoSub);
    }
}
