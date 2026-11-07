using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Accounts;

/// <summary>
/// Tra tài khoản theo claim "sub" của token (users.cognito_sub). Vai trò và trạng thái lấy từ bảng users ở mỗi request,
/// nên khóa hay đổi vai trò có hiệu lực ngay, không chờ token hết hạn.
/// </summary>
public sealed class AccountContextResolver(IUserRepository users) : IAccountContextResolver
{
    public async Task<AccountContext?> FindAsync(string subject, CancellationToken ct)
    {
        var user = await users.FindBySubjectAsync(subject, ct);
        return user is null ? null : new AccountContext(user.Id, ToRole(user.Role), ToStatus(user.Status));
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
