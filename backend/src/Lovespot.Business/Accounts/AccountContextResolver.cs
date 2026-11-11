using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Accounts;

/// <summary>
/// Tra tài khoản theo claim "sub" của token (users.cognito_sub). Vai trò và trạng thái lấy từ bảng users ở mỗi request,
/// nên khóa hay đổi vai trò có hiệu lực ngay, không chờ token hết hạn. Cũng tính xem người dùng đã đồng ý phiên bản
/// chính sách hiện hành chưa (BR-ADM-15).
/// </summary>
public sealed class AccountContextResolver(IUserRepository users, ISystemSettings settings) : IAccountContextResolver
{
    public async Task<AccountContext?> FindAsync(string subject, CancellationToken ct)
    {
        var user = await users.FindBySubjectAsync(subject, ct);
        if (user is null)
        {
            return null;
        }

        var consentRequired = false;
        if (ConsentPolicy.Applies(user.Role))
        {
            // Chưa đặt phiên bản chính sách thì không chặn (hoàn tất hồ sơ tự báo SYS_SETTING_MISSING).
            if (await settings.GetOptionalAsync<string>(SettingKeys.PolicyVersion, ct) is { } current)
            {
                var latest = await users.GetLatestConsentAsync(user.Id, ct);
                consentRequired = ConsentPolicy.IsRequired(user.Role, latest?.PolicyVersion, current);
            }
        }

        return new AccountContext(user.Id, ToRole(user.Role), ToStatus(user.Status), consentRequired);
    }

    internal static string ToRole(UserRole role) => role switch
    {
        UserRole.Member => Roles.Member,
        UserRole.Shop => Roles.Shop,
        UserRole.Staff => Roles.Staff,
        UserRole.Admin => Roles.Admin,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };

    internal static string ToStatus(UserStatus status) => status switch
    {
        UserStatus.Active => AccountStatuses.Active,
        UserStatus.Deactivated => AccountStatuses.Deactivated,
        UserStatus.Suspended => AccountStatuses.Suspended,
        UserStatus.Banned => AccountStatuses.Banned,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}

/// <summary>
/// BR-ACC-02, BR-ADM-15: Member và Shop đồng ý điều khoản khi đăng ký; Admin đổi phiên bản chính sách thì họ phải đồng ý
/// lại ở lần đăng nhập kế tiếp, chưa đồng ý thì chỉ gọi được sign-in, GET /api/me và API đồng ý chính sách.
/// Staff, Admin do hệ thống tạo (BR-ADM-13), không qua bước đồng ý.
/// </summary>
public static class ConsentPolicy
{
    public static bool Applies(UserRole role) => role is UserRole.Member or UserRole.Shop;

    /// <param name="latestVersion">Phiên bản của lần đồng ý gần nhất chưa rút; null khi không có.</param>
    public static bool IsRequired(UserRole role, string? latestVersion, string currentVersion) =>
        Applies(role) && latestVersion != currentVersion;
}

/// <summary>
/// BR-ACC-08, BR-ADM-13: tài khoản tự khóa mở lại bằng cách đăng nhập; Staff bị Admin vô hiệu (cũng là deactivated)
/// thì không tự mở, chỉ Admin mở lại.
/// </summary>
public static class ReactivationPolicy
{
    public static bool ReactivatesOnSignIn(UserRole role, UserStatus status) =>
        status == UserStatus.Deactivated && role is UserRole.Member or UserRole.Shop;
}

/// <summary>
/// BR-ACC-09: xóa tài khoản thì thông tin cá nhân được ẩn danh hóa và dòng users đánh dấu xóa mềm. Email và cognito_sub
/// đổi sang giá trị không trùng, không chứa dữ liệu cũ (hai cột này unique), để email cũ đăng ký lại được.
/// Vai trò, trạng thái giữ nguyên (lịch sử xử phạt vẫn trỏ tới dòng này).
/// </summary>
public static class AccountAnonymizer
{
    public const string DeletedName = "Tài khoản đã xóa";

    public static void Anonymize(User user, DateTime now)
    {
        user.CognitoSub = $"deleted:{user.Id:N}";
        user.Email = $"deleted-{user.Id:N}@deleted.invalid";
        user.EmailVerifiedAt = null;
        user.Phone = null;
        user.PhoneVerifiedAt = null;
        user.FullName = DeletedName;
        user.AvatarUrl = null;
        user.Bio = null;
        // ck_users_member_profile bắt Member có giới tính và ngày sinh: tạm giữ hai cột này với Member cho tới khi
        // duyệt đổi CHECK (cho phép trống khi deleted_at có giá trị).
        if (user.Role != UserRole.Member)
        {
            user.GenderId = null;
            user.BirthDate = null;
        }
        user.DeletedAt = now;
    }
}
