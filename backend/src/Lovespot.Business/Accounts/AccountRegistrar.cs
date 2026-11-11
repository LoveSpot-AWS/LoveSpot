using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Accounts;

/// <summary>
/// Phần chung khi tạo dòng users cho người vừa đăng nhập lần đầu: hoàn tất hồ sơ Member (UC-ACC-01)
/// và tạo tài khoản Shop (BR-PLC-11). Mỗi danh tính đăng nhập ứng với đúng một dòng users.
/// </summary>
public interface IAccountRegistrar
{
    /// <summary>
    /// Kiểm tra danh tính, email, phiên bản chính sách (BR-ACC-02), rồi thêm dòng users và consents vào unit of work.
    /// Người gọi bổ sung dữ liệu riêng của vai trò rồi gọi <see cref="SaveAsync"/>.
    /// </summary>
    Task<User> PrepareAsync(UserRole role, string fullName, string policyVersion, CancellationToken ct);

    /// <summary>Lưu một lần; hai request cùng lúc thì ràng buộc unique chặn và đổi thành lỗi nghiệp vụ.</summary>
    Task SaveAsync(CancellationToken ct);
}

public sealed class AccountRegistrar(
    IExternalIdentityProvider identityProvider,
    IUserRepository users,
    ISystemSettings settings,
    IUnitOfWork unitOfWork,
    IAuditActorScope auditActor,
    IIdentifierHasher hasher,
    TimeProvider clock) : IAccountRegistrar
{
    public async Task<User> PrepareAsync(UserRole role, string fullName, string policyVersion, CancellationToken ct)
    {
        var identity = await identityProvider.GetAsync(ct)
            ?? throw new AppException("AUTH_REQUIRED", "Cần đăng nhập.", 401);
        if (string.IsNullOrWhiteSpace(identity.Email))
        {
            throw new AppException("ACC_EMAIL_MISSING", "Tài khoản đăng nhập không có email.");
        }

        if (await users.SubjectExistsAsync(identity.Subject, ct))
        {
            throw ProfileExists();
        }

        var currentVersion = await settings.GetRequiredAsync<string>(SettingKeys.PolicyVersion, ct);
        if (policyVersion != currentVersion)
        {
            throw new AppException(
                "ACC_POLICY_VERSION_MISMATCH", "Chính sách đã có phiên bản mới; hãy xem và đồng ý lại.",
                details: new Dictionary<string, object?> { ["currentVersion"] = currentVersion });
        }

        var email = identity.Email.Trim().ToLowerInvariant();
        if (await users.EmailExistsAsync(email, ct))
        {
            throw EmailTaken();
        }

        // BR-ACC-19: email của tài khoản bị ban vĩnh viễn đã tự xóa không đăng ký lại được (Member và Shop).
        if (await users.AnyBannedIdentifierAsync([hasher.HashEmail(email)], ct))
        {
            throw new ForbiddenException(
                "ACC_REGISTRATION_BLOCKED", "Email này không thể dùng để đăng ký tài khoản.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var user = new User
        {
            CognitoSub = identity.Subject,
            Email = email,
            EmailVerifiedAt = identity.EmailVerified ? now : null,
            FullName = fullName.Trim(),
            Role = role,
            Status = UserStatus.Active,
            CreatedAt = now,
        };

        // Nhật ký ghi dòng users mới và các dòng đi kèm là do chính người dùng này tạo, không phải system.
        auditActor.ActAsUser(user.Id);

        users.Add(user);
        users.AddConsent(new Consent { UserId = user.Id, PolicyVersion = currentVersion, CreatedAt = now });
        return user;
    }

    public async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ix_users_cognito_sub")
        {
            throw ProfileExists();
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ix_users_email")
        {
            throw EmailTaken();
        }
    }

    private static ConflictException ProfileExists() => new("ACC_PROFILE_EXISTS", "Tài khoản đã được tạo.");

    private static ConflictException EmailTaken() => new("ACC_EMAIL_TAKEN", "Email đã được dùng cho tài khoản khác.");
}
