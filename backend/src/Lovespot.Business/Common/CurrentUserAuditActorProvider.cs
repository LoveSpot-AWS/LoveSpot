using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;

namespace Lovespot.Business.Common;

/// <summary>
/// Nối người dùng hiện tại (lớp API cung cấp) với người thay đổi mà nhật ký cần (lớp Data Access hỏi).
/// Có người dùng đăng nhập thì actor là user; không có (việc định kỳ, Guest) thì là system.
/// Script nạp dữ liệu, webhook cổng thanh toán, AI dùng provider riêng khi cài đặt.
/// </summary>
public sealed class CurrentUserAuditActorProvider(ICurrentUser currentUser) : IAuditActorProvider
{
    public (AuditActorType Type, Guid? Id) GetActor() =>
        currentUser.UserId is { } id ? (AuditActorType.User, id) : (AuditActorType.System, null);
}
