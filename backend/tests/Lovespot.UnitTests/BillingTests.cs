using Lovespot.Business.Billing;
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
        Assert.Equal(valid, _validator.Validate(new CreatePackageRequest(name, price, days, quota)).IsValid);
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
