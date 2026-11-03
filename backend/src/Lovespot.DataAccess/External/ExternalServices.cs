using Microsoft.Extensions.Logging;

namespace Lovespot.DataAccess.External;

// Kết nối dịch vụ ngoài thuộc lớp Data Access: cũng là "nguồn dữ liệu" như cơ sở dữ liệu.
// Nhà cung cấp chưa chọn (SRS mục 14), nên hiện chỉ có bản giả. Thay bản thật ở đây; lớp Business không phải sửa.

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}

public interface ISmsSender
{
    Task SendAsync(string phone, string message, CancellationToken ct);
}

public interface IAiClient
{
    /// <summary>Gọi mô hình AI. Đếm hạn mức và lưu ai_requests là việc của lớp Business.</summary>
    Task<string> CompleteAsync(string prompt, CancellationToken ct);
}

public sealed record PaymentCheckout(string GatewayTxnId, string RedirectUrl);

public interface IPaymentGateway
{
    Task<PaymentCheckout> CreateCheckoutAsync(Guid paymentId, int amount, CancellationToken ct);
}

public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        logger.LogInformation("[Email giả] Tới {To}: {Subject}", to, subject);
        return Task.CompletedTask;
    }
}

public sealed class LoggingSmsSender(ILogger<LoggingSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string phone, string message, CancellationToken ct)
    {
        logger.LogInformation("[SMS giả] Tới {Phone}", phone);
        return Task.CompletedTask;
    }
}

public sealed class NotConfiguredAiClient : IAiClient
{
    public Task<string> CompleteAsync(string prompt, CancellationToken ct) =>
        throw new NotSupportedException("Chưa cấu hình nhà cung cấp mô hình AI.");
}

public sealed class NotConfiguredPaymentGateway : IPaymentGateway
{
    public Task<PaymentCheckout> CreateCheckoutAsync(Guid paymentId, int amount, CancellationToken ct) =>
        throw new NotSupportedException("Chưa cấu hình cổng thanh toán.");
}
