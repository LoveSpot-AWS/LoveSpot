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


