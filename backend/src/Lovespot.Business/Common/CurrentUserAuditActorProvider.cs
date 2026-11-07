using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;

namespace Lovespot.Business.Common;

/// <summary>
/// Cho phép use case chỉ định người thay đổi khi người dùng hiện tại chưa có dòng users,
/// ví dụ hoàn tất hồ sơ lần đầu: dòng users mới phải ghi nhật ký là do chính người đó tạo, không phải system.
/// </summary>
public interface IAuditActorScope
{
    void ActAsUser(Guid userId);
}

/// <summary>
/// Nối người dùng hiện tại (lớp API cung cấp) với người thay đổi mà nhật ký cần (lớp Data Access hỏi).
/// Có người dùng đăng nhập thì actor là user; không có (việc định kỳ, Guest) thì là system.
/// Script nạp dữ liệu, webhook cổng thanh toán, AI dùng provider riêng khi cài đặt.
/// </summary>
public sealed class CurrentUserAuditActorProvider(ICurrentUser currentUser) : IAuditActorProvider, IAuditActorScope
{
    private Guid? _actingUserId;

    public void ActAsUser(Guid userId) => _actingUserId = userId;

    public (AuditActorType Type, Guid? Id) GetActor() =>
        (_actingUserId ?? currentUser.UserId) is { } id ? (AuditActorType.User, id) : (AuditActorType.System, null);
}
