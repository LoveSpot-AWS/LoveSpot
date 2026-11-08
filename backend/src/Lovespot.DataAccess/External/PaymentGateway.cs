using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Lovespot.DataAccess.External;

/// <param name="GatewayTxnId">Mã giao dịch cổng cấp ngay lúc tạo; null khi cổng chỉ trả mã trong thông báo kết quả.</param>
/// <param name="RedirectUrl">Trang thanh toán của cổng; web chuyển người dùng tới đây.</param>
public sealed record PaymentCheckout(string? GatewayTxnId, string RedirectUrl);

/// <summary>Kết quả cổng báo về (IPN), đã kiểm chữ ký.</summary>
public sealed record GatewayNotification(Guid PaymentId, string GatewayTxnId, int Amount, bool Success);

public enum GatewayTxnStatus
{
    Pending,
    Success,
    Failed,
    NotFound,
}

public sealed record GatewayQueryResult(GatewayTxnStatus Status, string? GatewayTxnId, int? Amount);

/// <summary>
/// Cổng thanh toán (BR-AI-08). Chưa chọn nhà cung cấp (VNPay, MoMo, PayOS): mỗi nhà cung cấp là một bản cài đặt,
/// lớp Business không đổi. Development dùng <see cref="FakePaymentGateway"/>.
/// </summary>
public interface IPaymentGateway
{
    /// <summary>Tên ghi vào payments.gateway.</summary>
    string Name { get; }

    /// <summary>Tạo giao dịch ở cổng, trả trang thanh toán.</summary>
    Task<PaymentCheckout> CreateCheckoutAsync(Guid paymentId, int amount, string description, CancellationToken ct);

    /// <summary>Kiểm chữ ký thông báo kết quả cổng gửi về; null khi chữ ký sai hoặc thiếu trường.</summary>
    GatewayNotification? VerifyNotification(IReadOnlyDictionary<string, string> fields);

    /// <summary>Hỏi cổng trạng thái giao dịch của một payment (dùng khi thanh toán chờ quá lâu, BR-AI-14).</summary>
    Task<GatewayQueryResult> QueryAsync(Guid paymentId, CancellationToken ct);

    /// <summary>
    /// Yêu cầu cổng hoàn toàn bộ giao dịch. Phase 1 chưa gọi: Admin hoàn ngoài hệ thống rồi xác nhận (BR-AI-13).
    /// </summary>
    Task RefundAsync(string gatewayTxnId, int amount, CancellationToken ct);
}

/// <summary>Chưa cấu hình cổng (môi trường thật khi chưa chọn nhà cung cấp): mọi thao tác báo lỗi.</summary>
public sealed class NotConfiguredPaymentGateway : IPaymentGateway
{
    public string Name => "not_configured";

    public Task<PaymentCheckout> CreateCheckoutAsync(Guid paymentId, int amount, string description, CancellationToken ct) =>
        throw new NotSupportedException("Chưa cấu hình cổng thanh toán.");

    public GatewayNotification? VerifyNotification(IReadOnlyDictionary<string, string> fields) => null;

    public Task<GatewayQueryResult> QueryAsync(Guid paymentId, CancellationToken ct) =>
        Task.FromResult(new GatewayQueryResult(GatewayTxnStatus.NotFound, null, null));

    public Task RefundAsync(string gatewayTxnId, int amount, CancellationToken ct) =>
        throw new NotSupportedException("Chưa cấu hình cổng thanh toán.");
}

/// <summary>Tạo thông báo kết quả có chữ ký như cổng thật gửi (chỉ cổng giả lập có).</summary>
public interface IPaymentGatewaySimulator
{
    IReadOnlyDictionary<string, string> BuildNotification(Guid paymentId, int amount, bool success);
}

/// <summary>
/// Cổng giả lập, chỉ dùng ở Development (lớp API chặn ở môi trường khác). Thông báo kết quả gồm paymentId, txnId,
/// amount, result (success hoặc failed) và signature = HMAC-SHA256 của "paymentId|txnId|amount|result" bằng khóa
/// Payments:Fake:Secret. Nhớ kết quả trong bộ nhớ để trả lời QueryAsync.
/// </summary>
public sealed class FakePaymentGateway(IConfiguration configuration) : IPaymentGateway, IPaymentGatewaySimulator
{
    private static readonly ConcurrentDictionary<Guid, (string TxnId, int Amount, bool Success)> Results = new();

    private byte[] Secret => Encoding.UTF8.GetBytes(configuration["Payments:Fake:Secret"]
        ?? throw new InvalidOperationException("Thiếu Payments:Fake:Secret."));

    private string ReturnUrl => configuration["Payments:Fake:ReturnUrl"] ?? "http://localhost:5174/billing/return";

    public string Name => "fake";

    public Task<PaymentCheckout> CreateCheckoutAsync(Guid paymentId, int amount, string description, CancellationToken ct) =>
        Task.FromResult(new PaymentCheckout(null, $"{ReturnUrl}?paymentId={paymentId}&amount={amount}"));

    public GatewayNotification? VerifyNotification(IReadOnlyDictionary<string, string> fields)
    {
        if (!fields.TryGetValue("paymentId", out var paymentId)
            || !fields.TryGetValue("txnId", out var txnId)
            || !fields.TryGetValue("amount", out var amount)
            || !fields.TryGetValue("result", out var result)
            || !fields.TryGetValue("signature", out var signature)
            || !Guid.TryParse(paymentId, out var pid)
            || !int.TryParse(amount, NumberStyles.None, CultureInfo.InvariantCulture, out var amt)
            || result is not ("success" or "failed"))
        {
            return null;
        }

        var expected = Sign(paymentId, txnId, amount, result);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature))
            ? new GatewayNotification(pid, txnId, amt, result == "success")
            : null;
    }

    public Task<GatewayQueryResult> QueryAsync(Guid paymentId, CancellationToken ct) =>
        Task.FromResult(Results.TryGetValue(paymentId, out var r)
            ? new GatewayQueryResult(r.Success ? GatewayTxnStatus.Success : GatewayTxnStatus.Failed, r.TxnId, r.Amount)
            : new GatewayQueryResult(GatewayTxnStatus.NotFound, null, null));

    public Task RefundAsync(string gatewayTxnId, int amount, CancellationToken ct) => Task.CompletedTask;

    public IReadOnlyDictionary<string, string> BuildNotification(Guid paymentId, int amount, bool success)
    {
        var txnId = "FAKE-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        Results[paymentId] = (txnId, amount, success);
        var result = success ? "success" : "failed";
        var amountText = amount.ToString(CultureInfo.InvariantCulture);
        return new Dictionary<string, string>
        {
            ["paymentId"] = paymentId.ToString(),
            ["txnId"] = txnId,
            ["amount"] = amountText,
            ["result"] = result,
            ["signature"] = Sign(paymentId.ToString(), txnId, amountText, result),
        };
    }

    private string Sign(string paymentId, string txnId, string amount, string result) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Secret, Encoding.UTF8.GetBytes($"{paymentId}|{txnId}|{amount}|{result}")));
}
