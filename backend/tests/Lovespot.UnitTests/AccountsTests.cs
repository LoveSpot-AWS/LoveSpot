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
        Assert.Null(user.GenderId);
        Assert.Null(user.BirthDate);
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

public class ShopClosingTests
{
    [Theory]
    [InlineData(Lovespot.DataAccess.Entities.ShopStatus.Pending, true)]
    [InlineData(Lovespot.DataAccess.Entities.ShopStatus.Approved, true)]
    [InlineData(Lovespot.DataAccess.Entities.ShopStatus.Rejected, false)]
    [InlineData(Lovespot.DataAccess.Entities.ShopStatus.Closed, false)]   // BR-ACC-18: Shop tự xóa thì địa điểm mở cho Shop khác
    public void BR_ACC_18_closed_shop_releases_place(Lovespot.DataAccess.Entities.ShopStatus status, bool holds) =>
        Assert.Equal(holds, Lovespot.Business.Places.ShopRules.HoldsPlace(status));
}

public class BannedIdentifierHashTests
{
    private static HmacIdentifierHasher Hasher(string? key) => new(new OneValueConfiguration(HmacIdentifierHasher.ConfigKey, key));

    private sealed class OneValueConfiguration(string key, string? value) : Microsoft.Extensions.Configuration.IConfiguration
    {
        public string? this[string k] { get => k == key ? value : null; set => throw new NotSupportedException(); }

        public IEnumerable<Microsoft.Extensions.Configuration.IConfigurationSection> GetChildren() => [];

        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => throw new NotSupportedException();

        public Microsoft.Extensions.Configuration.IConfigurationSection GetSection(string k) => throw new NotSupportedException();
    }

    private const string Key = "unit-test-identifier-hash-key-0123456789";

    [Fact]
    public void BR_ACC_19_email_hash_ignores_case_and_spaces() =>
        Assert.Equal(Hasher(Key).HashEmail("A@X.vn"), Hasher(Key).HashEmail(" a@x.vn "));

    [Fact]
    public void BR_ACC_19_hash_does_not_contain_original_and_depends_on_key()
    {
        var h = Hasher(Key).HashEmail("a@x.vn");
        Assert.Equal(64, h.Length);
        Assert.DoesNotContain("a@x.vn", h);
        Assert.NotEqual(h, Hasher(Key + "-other").HashEmail("a@x.vn"));
        // HMAC chứ không phải SHA-256 trơn: không dò ngược bằng cách băm thử danh sách email.
        Assert.NotEqual(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("a@x.vn"u8)), h);
    }

    [Fact]
    public void BR_ACC_19_missing_or_short_key_is_a_configuration_error()
    {
        Assert.Equal("SYS_CONFIG_MISSING", Assert.Throws<Lovespot.Business.Common.AppException>(() => Hasher(null).HashEmail("a@x.vn")).Code);
        Assert.Equal("SYS_CONFIG_MISSING", Assert.Throws<Lovespot.Business.Common.AppException>(() => Hasher("short").HashPhone("+84901")).Code);
    }
}

public class UserFeatureGuardTests
{
    private sealed class Caller(string? role) : Lovespot.Business.Common.ICurrentUser
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public string? Role => role;
        public string? Status => "active";
    }

    [Theory]
    [InlineData("member", true)]
    [InlineData("shop", true)]
    [InlineData("staff", false)]   // Staff, Admin dùng web quản trị, không gọi API /api/me/* của người dùng
    [InlineData("admin", false)]
    public void Web_user_features_only_for_member_and_shop(string role, bool allowed)
    {
        var caller = new Caller(role);
        if (allowed)
        {
            Assert.Equal(caller.UserId, UserFeatureGuard.RequireMemberOrShop(caller));
        }
        else
        {
            Assert.Equal("NTF_ROLE_NOT_ALLOWED",
                Assert.Throws<Lovespot.Business.Common.ForbiddenException>(() => UserFeatureGuard.RequireMemberOrShop(caller, "NTF_ROLE_NOT_ALLOWED")).Code);
        }
    }
}
