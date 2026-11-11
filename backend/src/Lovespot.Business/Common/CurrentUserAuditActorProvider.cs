using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;

namespace Lovespot.Business.Common;

/// <summary>
/// Cho phép use case chỉ định người thay đổi và lý do ghi vào nhật ký, khi không lấy được từ người dùng hiện tại.
/// Phải gọi trước khi lưu: giá trị được gán vào transaction lúc transaction bắt đầu.
/// </summary>
public interface IAuditActorScope
{
    /// <summary>Người dùng hiện tại chưa có dòng users, ví dụ hoàn tất hồ sơ lần đầu.</summary>
    void ActAsUser(Guid userId);

    /// <summary>Thay đổi đến từ thông báo của cổng thanh toán (BR-ADM-03).</summary>
    void ActAsPaymentGateway();

    /// <summary>Thay đổi do script nạp dữ liệu (BR-ADM-03, BR-PLC-17).</summary>
    void ActAsImport();

    /// <summary>Lý do của thao tác, ghi vào audit_logs.reason (ví dụ Admin xác nhận hoàn tiền, BR-AI-13).</summary>
    void WithReason(string reason);
}

/// <summary>
/// Nối người dùng hiện tại (lớp API cung cấp) với người thay đổi mà nhật ký cần (lớp Data Access hỏi).
/// Có người dùng đăng nhập thì actor là user; không có (việc định kỳ, Guest) thì là system.
/// </summary>
public sealed class CurrentUserAuditActorProvider(ICurrentUser currentUser) : IAuditActorProvider, IAuditActorScope
{
    private Guid? _actingUserId;
    private bool _paymentGateway;
    private bool _import;
    private string? _reason;

    public void ActAsUser(Guid userId) => _actingUserId = userId;

    public void ActAsPaymentGateway() => _paymentGateway = true;

    public void ActAsImport() => _import = true;

    public void WithReason(string reason) => _reason = reason;

    public (AuditActorType Type, Guid? Id) GetActor()
    {
        if (_paymentGateway)
        {
            return (AuditActorType.PaymentGateway, null);
        }

        if (_import)
        {
            return (AuditActorType.Import, null);
        }

        return (_actingUserId ?? currentUser.UserId) is { } id ? (AuditActorType.User, id) : (AuditActorType.System, null);
    }

    public string? GetReason() => _reason;
}
