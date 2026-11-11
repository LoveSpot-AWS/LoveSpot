using Microsoft.Extensions.Logging;

namespace Lovespot.DataAccess.External;

/// <summary>Email đã có tài khoản đăng nhập ở nhà cung cấp danh tính.</summary>
public sealed class IdentityUserExistsException(string message) : Exception(message)
{
}

/// <summary>
/// Quản trị tài khoản đăng nhập ở nhà cung cấp danh tính (Amazon Cognito) – BR-ADM-13: Admin tạo Staff, hệ thống tạo tài
/// khoản đăng nhập và gửi mật khẩu tạm, Staff đổi mật khẩu ở lần đầu. Bản Cognito thật dùng AdminCreateUser,
/// AdminDisableUser, AdminEnableUser, AdminDeleteUser; chưa thêm vì chưa chốt user pool và region.
/// Development dùng <see cref="FakeIdentityAdmin"/>.
/// </summary>
public interface IIdentityAdmin
{
    /// <summary>Tạo tài khoản đăng nhập; nhà cung cấp tự gửi mật khẩu tạm tới email. Trả về "sub".</summary>
    /// <exception cref="IdentityUserExistsException">Email đã có tài khoản đăng nhập.</exception>
    Task<string> CreateUserAsync(string email, string fullName, CancellationToken ct);

    /// <summary>Không cho đăng nhập nữa (Staff bị vô hiệu).</summary>
    Task DisableUserAsync(string subject, CancellationToken ct);

    Task EnableUserAsync(string subject, CancellationToken ct);

    /// <summary>Bù lại khi tạo dòng users thất bại sau khi đã tạo tài khoản đăng nhập.</summary>
    Task DeleteUserAsync(string subject, CancellationToken ct);
}

/// <summary>Chưa cấu hình (môi trường thật khi chưa gắn Cognito): mọi thao tác báo lỗi.</summary>
public sealed class NotConfiguredIdentityAdmin : IIdentityAdmin
{
    public Task<string> CreateUserAsync(string email, string fullName, CancellationToken ct) =>
        throw new NotSupportedException("Chưa cấu hình quản trị tài khoản đăng nhập (Identity:Admin).");

    public Task DisableUserAsync(string subject, CancellationToken ct) =>
        throw new NotSupportedException("Chưa cấu hình quản trị tài khoản đăng nhập (Identity:Admin).");

    public Task EnableUserAsync(string subject, CancellationToken ct) =>
        throw new NotSupportedException("Chưa cấu hình quản trị tài khoản đăng nhập (Identity:Admin).");

    public Task DeleteUserAsync(string subject, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>
/// Bản giả cho Development (Identity:Admin = Fake): "sub" là "fake-staff-{guid}"; đăng nhập bằng POST /api/dev/token với
/// sub này. Không sinh và không ghi mật khẩu tạm (mật khẩu không bao giờ vào nhật ký).
/// </summary>
public sealed class FakeIdentityAdmin(ILogger<FakeIdentityAdmin> logger) : IIdentityAdmin
{
    private readonly HashSet<string> _emails = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    public Task<string> CreateUserAsync(string email, string fullName, CancellationToken ct)
    {
        lock (_gate)
        {
            if (email.Contains("[identity-exists]", StringComparison.Ordinal) || !_emails.Add(email))
            {
                throw new IdentityUserExistsException("Email đã có tài khoản đăng nhập.");
            }
        }

        var subject = $"fake-staff-{Guid.NewGuid():N}";
        logger.LogInformation("[Cognito giả] Tạo tài khoản đăng nhập {Subject}; mật khẩu tạm gửi qua email", subject);
        return Task.FromResult(subject);
    }

    public Task DisableUserAsync(string subject, CancellationToken ct)
    {
        logger.LogInformation("[Cognito giả] Vô hiệu {Subject}", subject);
        return Task.CompletedTask;
    }

    public Task EnableUserAsync(string subject, CancellationToken ct)
    {
        logger.LogInformation("[Cognito giả] Mở lại {Subject}", subject);
        return Task.CompletedTask;
    }

    public Task DeleteUserAsync(string subject, CancellationToken ct)
    {
        logger.LogInformation("[Cognito giả] Xóa {Subject}", subject);
        return Task.CompletedTask;
    }
}
