using FluentValidation;

namespace Lovespot.Business.Billing;

/// <param name="DurationDays">Null là không hết hạn (gói Free).</param>
/// <param name="Purchasable">Mua được: đang bán, giá lớn hơn 0, không phải gói Free.</param>
public sealed record PackageDto(
    int Id, string Name, int Price, int? DurationDays, int AiQuota, bool IsActive, bool IsFree, bool Purchasable);

/// <param name="Status">"active", "expired", "cancelled".</param>
public sealed record SubscriptionDto(
    Guid Id, PackageDto Package, string Status, DateTime StartAt, DateTime? EndAt, DateTime CreatedAt);

/// <param name="Status">"pending", "success", "failed", "refunded".</param>
public sealed record PaymentDto(
    Guid Id,
    Guid SubscriptionId,
    int PackageId,
    string PackageName,
    int Amount,
    string Gateway,
    string? GatewayTxnId,
    string Status,
    DateTime? PaidAt,
    DateTime? RefundedAt,
    DateTime CreatedAt);

public sealed record AdminPaymentDto(
    PaymentDto Payment, Guid UserId, string UserEmail, string UserFullName, string SubscriptionStatus);

/// <param name="RedirectUrl">Trang thanh toán của cổng; web chuyển người dùng tới đây.</param>
public sealed record CheckoutDto(Guid PaymentId, Guid SubscriptionId, int Amount, string RedirectUrl);

public sealed record GatewayAckDto(bool Ok);

public sealed record CheckoutRequest(int PackageId);

/// <param name="Result">"success" hoặc "failed".</param>
/// <param name="Amount">Bỏ trống để dùng đúng số tiền của thanh toán; điền để thử trường hợp lệch số tiền.</param>
public sealed record SimulatePaymentRequest(string? Result, int? Amount = null);

/// <param name="Reason">Bắt buộc (BR-ADM-15: mọi thao tác gói là chỉnh tham số vận hành), ghi vào audit_logs.reason.</param>
public sealed record CreatePackageRequest(string? Name, int Price, int? DurationDays, int AiQuota, string? Reason);

/// <summary>Trường null thì giữ nguyên. DurationDays = 0 để bỏ thời hạn (chỉ với gói giá 0).</summary>
/// <param name="AiQuota">Số lượt AI: tạm không áp dụng (BR-AI-10); web quản trị ẩn ô này, cột vẫn giữ.</param>
/// <param name="Reason">Bắt buộc (BR-ADM-15, UC-AI-06), ghi vào audit_logs.reason.</param>
public sealed record UpdatePackageRequest(string? Name, int? Price, int? DurationDays, int? AiQuota, string? Reason);

/// <summary>Ngừng bán hoặc bán lại gói (BR-AI-07).</summary>
/// <param name="Reason">Bắt buộc (BR-ADM-15, UC-AI-06), ghi vào audit_logs.reason.</param>
public sealed record SetPackageActiveRequest(string? Reason);

public sealed record RefundRequest(string? Reason);

/// <param name="Status">"pending", "success", "failed", "refunded"; bỏ trống là tất cả.</param>
public sealed record AdminPaymentsQuery(string? Status = null, Guid? UserId = null, int Page = 1, int PageSize = 20);

public sealed class CreatePackageRequestValidator : AbstractValidator<CreatePackageRequest>
{
    public CreatePackageRequestValidator()
    {
        RuleFor(x => x.Name).Must(n => n is not null && n.Trim().Length is >= 1 and <= 100).WithMessage("Tên gói từ 1 đến 100 ký tự.");
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0);
        RuleFor(x => x.AiQuota).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Cần nhập lý do tạo gói.").MaximumLength(1000);
        RuleFor(x => x.DurationDays).GreaterThan(0).When(x => x.DurationDays is not null);
        // BR-AI-03: gói trả phí có thời hạn, hết hạn thì về gói Free.
        RuleFor(x => x.DurationDays).NotNull().When(x => x.Price > 0).WithMessage("Gói trả phí cần có số ngày hiệu lực.");
    }
}

public sealed class UpdatePackageRequestValidator : AbstractValidator<UpdatePackageRequest>
{
    public UpdatePackageRequestValidator()
    {
        RuleFor(x => x.Name).Must(n => n!.Trim().Length is >= 1 and <= 100).When(x => x.Name is not null)
            .WithMessage("Tên gói từ 1 đến 100 ký tự.");
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0).When(x => x.Price is not null);
        RuleFor(x => x.AiQuota).GreaterThanOrEqualTo(0).When(x => x.AiQuota is not null);
        RuleFor(x => x.DurationDays).GreaterThanOrEqualTo(0).When(x => x.DurationDays is not null);
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Cần nhập lý do sửa gói.").MaximumLength(1000);
    }
}

public sealed class RefundRequestValidator : AbstractValidator<RefundRequest>
{
    /// <summary>BR-AI-13: xác nhận hoàn tiền bắt buộc có lý do.</summary>
    public RefundRequestValidator() =>
        RuleFor(x => x.Reason).Must(r => r is not null && r.Trim().Length is >= 1 and <= 1000)
            .WithMessage("Cần lý do hoàn tiền (tối đa 1000 ký tự).");
}

public sealed class SimulatePaymentRequestValidator : AbstractValidator<SimulatePaymentRequest>
{
    public SimulatePaymentRequestValidator()
    {
        RuleFor(x => x.Result).Must(r => r is "success" or "failed").WithMessage("Result là success hoặc failed.");
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0).When(x => x.Amount is not null);
    }
}

public sealed class AdminPaymentsQueryValidator : AbstractValidator<AdminPaymentsQuery>
{
    public AdminPaymentsQueryValidator()
    {
        RuleFor(x => x.Status).Must(s => s is null or "pending" or "success" or "failed" or "refunded")
            .WithMessage("Trạng thái là pending, success, failed hoặc refunded.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

public sealed class SetPackageActiveRequestValidator : AbstractValidator<SetPackageActiveRequest>
{
    /// <summary>BR-ADM-15, UC-AI-06: ngừng bán, bán lại gói bắt buộc lý do.</summary>
    public SetPackageActiveRequestValidator() =>
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Cần nhập lý do.").MaximumLength(1000);
}
