using Lovespot.Business.Billing;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.External;
using Microsoft.Extensions.Configuration;

namespace Lovespot.UnitTests;

public class PackageValidationTests
{
    private readonly CreatePackageRequestValidator _validator = new();

    [Theory]
    [InlineData("Plus", 49000, 30, 10, true)]
    [InlineData("Free 2", 0, null, 3, true)]      // giá 0 thì không cần thời hạn
    [InlineData("Plus", 49000, null, 10, false)]  // BR-AI-03: gói trả phí có thời hạn
    [InlineData("Plus", -1, 30, 10, false)]
    [InlineData("Plus", 49000, 0, 10, false)]
    [InlineData("Plus", 49000, 30, -1, false)]
    [InlineData("  ", 49000, 30, 10, false)]
    public void Create_package(string name, int price, int? days, int quota, bool valid) =>
        Assert.Equal(valid, _validator.Validate(new CreatePackageRequest(name, price, days, quota, "Mở gói mới")).IsValid);

    /// <summary>BR-ADM-15, UC-AI-06: tạo, sửa, ngừng bán, bán lại gói đều bắt buộc lý do.</summary>
    [Theory]
    [InlineData("Ra mắt gói", true)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void BR_ADM_15_package_actions_require_reason(string? reason, bool valid)
    {
        Assert.Equal(valid, _validator.Validate(new CreatePackageRequest("Plus", 49000, 30, 0, reason)).IsValid);
        Assert.Equal(valid, new UpdatePackageRequestValidator().Validate(new UpdatePackageRequest(null, 59000, null, null, reason)).IsValid);
        Assert.Equal(valid, new SetPackageActiveRequestValidator().Validate(new SetPackageActiveRequest(reason)).IsValid);
    }
}

public class RefundValidationTests
{
    [Theory]
    [InlineData("Đã hoàn qua cổng", true)]
    [InlineData("   ", false)]  // BR-AI-13: bắt buộc có lý do
    [InlineData(null, false)]
    public void BR_AI_13_refund_requires_reason(string? reason, bool valid) =>
        Assert.Equal(valid, new RefundRequestValidator().Validate(new RefundRequest(reason)).IsValid);
}

public class FakePaymentGatewayTests
{
    private static FakePaymentGateway NewGateway(string secret = "test-secret-0123456789") => new(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Payments:Fake:Secret"] = secret }).Build());

    [Fact]
    public void Signed_notification_is_verified()
    {
        var gateway = NewGateway();
        var paymentId = Guid.NewGuid();
        var fields = gateway.BuildNotification(paymentId, 49000, success: true);

        var notification = gateway.VerifyNotification(fields);

        Assert.NotNull(notification);
        Assert.Equal(paymentId, notification.PaymentId);
        Assert.Equal(49000, notification.Amount);
        Assert.True(notification.Success);
    }

    [Fact]
    public void Tampered_amount_is_rejected()
    {
        var gateway = NewGateway();
        var fields = new Dictionary<string, string>(gateway.BuildNotification(Guid.NewGuid(), 49000, success: true))
        {
            ["amount"] = "1000",
        };

        Assert.Null(gateway.VerifyNotification(fields));
    }

    [Fact]
    public void Other_secret_is_rejected()
    {
        var fields = NewGateway("secret-a-0123456789").BuildNotification(Guid.NewGuid(), 49000, success: true);
        Assert.Null(NewGateway("secret-b-0123456789").VerifyNotification(fields));
    }

    [Fact]
    public async Task Query_returns_simulated_result()
    {
        var gateway = NewGateway();
        var paymentId = Guid.NewGuid();
        Assert.Equal(GatewayTxnStatus.NotFound, (await gateway.QueryAsync(paymentId, CancellationToken.None)).Status);

        gateway.BuildNotification(paymentId, 49000, success: false);
        Assert.Equal(GatewayTxnStatus.Failed, (await gateway.QueryAsync(paymentId, CancellationToken.None)).Status);
    }
}

public class RenewalRefundTests
{
    private static readonly DateTime Nov8 = new(2026, 11, 8, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>Mua Plus 30 ngày ngày 8/11, gia hạn thêm 30 ngày: khoảng 1 [8/11, 8/12], khoảng 2 [8/12, 7/1].</summary>
    private static (Subscription First, Subscription Renewal, IReadOnlyList<Subscription> Chain) PlusRenewedOnce()
    {
        var first = new Subscription { PackageId = 4, StartAt = Nov8, EndAt = Nov8.AddDays(30), Status = SubscriptionStatus.Cancelled };
        var renewal = new Subscription { PackageId = 4, StartAt = first.EndAt!.Value, EndAt = Nov8.AddDays(60), Status = SubscriptionStatus.Active };
        var unrelated = new Subscription { PackageId = 4, StartAt = Nov8.AddDays(-90), EndAt = Nov8.AddDays(-60), Status = SubscriptionStatus.Expired };
        return (first, renewal, RenewalChain.Build([unrelated, first, renewal], renewal, new HashSet<Guid> { first.Id, renewal.Id, unrelated.Id }));
    }

    [Fact]
    public void Chain_links_contiguous_rows_only()
    {
        var (first, renewal, chain) = PlusRenewedOnce();
        Assert.Equal([first, renewal], chain);
    }

    [Fact]
    public void BR_AI_13_refund_renewal_keeps_prepaid_days()
    {
        var (first, renewal, chain) = PlusRenewedOnce();

        // Hoàn lần gia hạn khi còn trong khoảng đã trả trước: hạn lùi về 8/12, người dùng giữ gói.
        var outcome = RenewalChain.RemovePeriod(chain, renewal, now: Nov8.AddDays(5));

        Assert.Same(first, outcome.Current);
        Assert.True(outcome.StillValid);
        Assert.Equal(Nov8.AddDays(30), outcome.Current!.EndAt);
        Assert.Equal(SubscriptionStatus.Cancelled, renewal.Status);
    }

    [Fact]
    public void BR_AI_13_refund_renewal_after_prepaid_days_passed_expires()
    {
        var (first, renewal, chain) = PlusRenewedOnce();

        // Hoàn lần gia hạn khi đã qua 8/12: hạn sau khi trừ đã qua, gói expired và về Free.
        var outcome = RenewalChain.RemovePeriod(chain, renewal, now: Nov8.AddDays(40));

        Assert.Same(first, outcome.Current);
        Assert.False(outcome.StillValid);
    }

    [Fact]
    public void Refund_earlier_purchase_shifts_later_periods_back()
    {
        var (first, renewal, chain) = PlusRenewedOnce();

        var outcome = RenewalChain.RemovePeriod(chain, first, now: Nov8.AddDays(5));

        Assert.Same(renewal, outcome.Current);
        Assert.True(outcome.StillValid);
        Assert.Equal(Nov8, renewal.StartAt);
        Assert.Equal(Nov8.AddDays(30), renewal.EndAt);
    }

    [Fact]
    public void Refunded_row_is_not_linked_into_chain()
    {
        // Lần gia hạn [8/12, 7/1] đã hoàn (vẫn giữ khoảng cũ), rồi mua lại cùng khoảng; sau đó gia hạn tiếp từ 7/1.
        var first = new Subscription { PackageId = 4, StartAt = Nov8, EndAt = Nov8.AddDays(30), Status = SubscriptionStatus.Cancelled };
        var refunded = new Subscription { PackageId = 4, StartAt = Nov8.AddDays(30), EndAt = Nov8.AddDays(60), Status = SubscriptionStatus.Cancelled };
        var rebought = new Subscription { PackageId = 4, StartAt = Nov8.AddDays(30), EndAt = Nov8.AddDays(60), Status = SubscriptionStatus.Cancelled };
        var latest = new Subscription { PackageId = 4, StartAt = Nov8.AddDays(60), EndAt = Nov8.AddDays(90), Status = SubscriptionStatus.Active };
        var paid = new HashSet<Guid> { first.Id, rebought.Id, latest.Id };

        Assert.Equal([first, rebought, latest], RenewalChain.Build([first, refunded, rebought, latest], latest, paid));
    }

    [Fact]
    public void Refund_only_purchase_returns_to_free()
    {
        var only = new Subscription { PackageId = 4, StartAt = Nov8, EndAt = Nov8.AddDays(30), Status = SubscriptionStatus.Active };

        var outcome = RenewalChain.RemovePeriod(RenewalChain.Build([only], only, new HashSet<Guid> { only.Id }), only, now: Nov8.AddDays(1));

        Assert.Null(outcome.Current);
        Assert.False(outcome.StillValid);
    }
}
