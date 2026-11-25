using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Billing;

public interface IAdminBillingService
{
    Task<IReadOnlyList<PackageDto>> ListPackagesAsync(CancellationToken ct);
    Task<PackageDto> CreatePackageAsync(CreatePackageRequest request, CancellationToken ct);
    Task<PackageDto> UpdatePackageAsync(int id, UpdatePackageRequest request, CancellationToken ct);
    Task<PackageDto> SetPackageActiveAsync(int id, bool active, SetPackageActiveRequest request, CancellationToken ct);
    Task<PageResult<AdminPaymentDto>> ListPaymentsAsync(AdminPaymentsQuery query, CancellationToken ct);
    Task<AdminPaymentDto> ConfirmRefundAsync(Guid paymentId, RefundRequest request, CancellationToken ct);
}

/// <summary>UC-AI-06 Cấu hình gói (Admin), đối soát thanh toán, xác nhận hoàn tiền (BR-AI-13).</summary>
public sealed class AdminBillingService(
    IBillingRepository billing,
    ISystemSettings settings,
    SubscriptionLifecycle lifecycle,
    IExclusiveLock locks,
    IAuditActorScope auditScope,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<CreatePackageRequest> createValidator,
    IValidator<UpdatePackageRequest> updateValidator,
    IValidator<SetPackageActiveRequest> activeValidator,
    IValidator<AdminPaymentsQuery> paymentsValidator,
    IValidator<RefundRequest> refundValidator) : IAdminBillingService
{
    public async Task<IReadOnlyList<PackageDto>> ListPackagesAsync(CancellationToken ct)
    {
        var freeId = await FreePackageIdAsync(ct);
        return (await billing.ListPackagesAsync(null, activeOnly: false, ct)).Select(p => BillingMapper.ToDto(p, freeId)).ToList();
    }

    /// <summary>BR-AI-07: Admin tạo gói. Gói thu phí Shop chưa có (BR-AI-11), nên gói luôn dành cho người dùng.</summary>
    public async Task<PackageDto> CreatePackageAsync(CreatePackageRequest request, CancellationToken ct)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);
        // BR-ADM-15: mọi thao tác gói bắt buộc lý do, ghi vào audit_logs.reason (đặt trước khi mở transaction).
        auditScope.WithReason(request.Reason!.Trim());
        var package = new Package
        {
            Name = request.Name!.Trim(),
            Target = PackageTarget.User,
            Price = request.Price,
            DurationDays = request.DurationDays,
            AiQuota = request.AiQuota,
            IsActive = true,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        billing.AddPackage(package);
        await unitOfWork.SaveChangesAsync(ct);
        return BillingMapper.ToDto(package, await FreePackageIdAsync(ct));
    }

    /// <summary>
    /// BR-AI-10: đổi số lượt AI áp dụng ngay cho người đang dùng (lượt đọc từ gói lúc kiểm tra). Đổi giá, thời hạn chỉ
    /// áp dụng cho lần mua sau: giá đã chốt vào thanh toán, thời hạn đã chốt vào đăng ký. Gói Free giữ giá 0, không hết hạn.
    /// </summary>
    public async Task<PackageDto> UpdatePackageAsync(int id, UpdatePackageRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);
        // BR-ADM-15, UC-AI-06: mỗi lần sửa gói bắt buộc lý do, ghi vào audit_logs.reason (đặt trước khi mở transaction).
        auditScope.WithReason(request.Reason!.Trim());
        var package = await billing.GetPackageForUpdateAsync(id, ct) ?? throw PackageNotFound();
        var freeId = await FreePackageIdAsync(ct);

        var price = request.Price ?? package.Price;
        var duration = request.DurationDays switch
        {
            null => package.DurationDays,
            0 => null,
            var days => days,
        };

        if (package.Id == freeId && (price != 0 || duration is not null))
        {
            throw FreeLocked();
        }

        if (price > 0 && duration is null)
        {
            throw new AppException("BILL_INVALID_PACKAGE", "Gói trả phí cần có số ngày hiệu lực.");
        }

        if (request.Name is { } name)
        {
            package.Name = name.Trim();
        }

        package.Price = price;
        package.DurationDays = duration;
        if (request.AiQuota is { } quota)
        {
            package.AiQuota = quota;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return BillingMapper.ToDto(package, freeId);
    }

    /// <summary>
    /// BR-AI-07: gói không bị xóa, chỉ ngừng bán. Người đang dùng giữ gói tới hết hạn. Gói Free không ngừng bán. BR-ADM-15:
    /// ngừng bán, bán lại bắt buộc lý do, ghi vào audit_logs.reason.
    /// </summary>
    public async Task<PackageDto> SetPackageActiveAsync(int id, bool active, SetPackageActiveRequest request, CancellationToken ct)
    {
        await activeValidator.ValidateAndThrowAsync(request, ct);
        auditScope.WithReason(request.Reason!.Trim());
        var package = await billing.GetPackageForUpdateAsync(id, ct) ?? throw PackageNotFound();
        var freeId = await FreePackageIdAsync(ct);
        if (package.Id == freeId && !active)
        {
            throw FreeLocked();
        }

        package.IsActive = active;
        await unitOfWork.SaveChangesAsync(ct);
        return BillingMapper.ToDto(package, freeId);
    }

    public async Task<PageResult<AdminPaymentDto>> ListPaymentsAsync(AdminPaymentsQuery query, CancellationToken ct)
    {
        await paymentsValidator.ValidateAndThrowAsync(query, ct);
        PaymentStatus? status = query.Status switch
        {
            "pending" => PaymentStatus.Pending,
            "success" => PaymentStatus.Success,
            "failed" => PaymentStatus.Failed,
            "refunded" => PaymentStatus.Refunded,
            _ => null,
        };
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await billing.ListPaymentsAsync(query.UserId, status, page.Skip, page.Take, ct);
        return page.ToResult(rows, ToAdminDto);
    }

    /// <summary>
    /// BR-AI-13: Admin đã hoàn toàn bộ giao dịch ngoài hệ thống rồi xác nhận, kèm lý do (ghi vào nhật ký).
    /// Chỉ hoàn thanh toán thành công; thanh toán chuyển refunded. BR-AI-09: không hoàn một phần.
    /// Thanh toán thuộc chuỗi gia hạn của gói đang dùng: chỉ trừ khoảng thời gian của lần đó, người dùng giữ phần đã trả
    /// (<see cref="RenewalChain.RemovePeriod"/>); hạn mới đã qua thì gói expired, về gói Free. Chuỗi chỉ có lần này thì
    /// gói bị hủy, về gói Free. Thanh toán của gói đã hết hạn hoặc đã bị thay thì chỉ đánh dấu đăng ký đó cancelled.
    /// </summary>
    public async Task<AdminPaymentDto> ConfirmRefundAsync(Guid paymentId, RefundRequest request, CancellationToken ct)
    {
        await refundValidator.ValidateAndThrowAsync(request, ct);
        auditScope.WithReason(request.Reason!.Trim());

        await locks.RunAsync(BillingLocks.Payment(paymentId), async c =>
        {
            var payment = await billing.GetPaymentForUpdateAsync(paymentId, c)
                ?? throw new NotFoundException("BILL_PAYMENT_NOT_FOUND", "Không tìm thấy thanh toán.");
            await locks.LockAsync(BillingLocks.User(payment.UserId), c);
            if (payment.Status != PaymentStatus.Success)
            {
                throw new ConflictException("BILL_NOT_REFUNDABLE", "Chỉ hoàn được thanh toán đã thành công.");
            }

            var now = clock.GetUtcNow().UtcDateTime;
            payment.Status = PaymentStatus.Refunded;
            payment.RefundedAt = now;

            var subscription = await billing.GetSubscriptionForUpdateAsync(payment.SubscriptionId, c);
            if (subscription is null)
            {
                return;
            }

            var samePackage = await billing.GetSubscriptionsOfPackageForUpdateAsync(payment.UserId, subscription.PackageId, c);
            var active = samePackage.FirstOrDefault(s => s.Status == SubscriptionStatus.Active && s.EndAt is not null);
            var paidIds = await billing.GetSubscriptionIdsWithPaymentAsync(
                samePackage.Select(s => s.Id).ToList(), PaymentStatus.Success, c);
            IReadOnlyList<Subscription> chain = active is null ? [] : RenewalChain.Build(samePackage, active, paidIds);
            if (!chain.Contains(subscription))
            {
                subscription.Status = SubscriptionStatus.Cancelled;
                return;
            }

            var outcome = RenewalChain.RemovePeriod(chain, subscription, now);
            await unitOfWork.SaveChangesAsync(c);
            if (outcome.Current is { } current)
            {
                current.Status = outcome.StillValid ? SubscriptionStatus.Active : SubscriptionStatus.Expired;
                await unitOfWork.SaveChangesAsync(c);
            }

            if (!outcome.StillValid)
            {
                await lifecycle.AssignFreeAsync(payment.UserId, now, c);
            }
        }, ct);

        return ToAdminDto(await billing.GetPaymentDetailsAsync(paymentId, ct)
            ?? throw new NotFoundException("BILL_PAYMENT_NOT_FOUND", "Không tìm thấy thanh toán."));
    }

    private static AdminPaymentDto ToAdminDto(PaymentDetails d) => new(
        BillingMapper.ToDto(d), d.User.Id, d.User.Email, d.User.FullName, Naming.ToSnakeCase(d.Subscription.Status.ToString()));

    private Task<int> FreePackageIdAsync(CancellationToken ct) => settings.GetRequiredAsync<int>(SettingKeys.FreePackageId, ct);

    private static NotFoundException PackageNotFound() => new("BILL_PACKAGE_NOT_FOUND", "Không tìm thấy gói.");

    private static ConflictException FreeLocked() =>
        new("BILL_FREE_PACKAGE_LOCKED", "Gói Free luôn giá 0, không hết hạn và không ngừng bán; chỉ đổi tên và số lượt AI.");
}

public interface IDevBillingTools
{
    Task<PaymentDto> SimulateAsync(Guid paymentId, SimulatePaymentRequest request, CancellationToken ct);
    Task<SubscriptionDto> ExpireMySubscriptionNowAsync(CancellationToken ct);
}

/// <summary>
/// Công cụ thử ở Development: giả lập cổng báo kết quả (đi qua đúng đường xử lý IPN thật), và cho gói đang dùng
/// hết hạn ngay để thử việc định kỳ. Lớp API chỉ mở các endpoint này ở Development.
/// </summary>
public sealed class DevBillingTools(
    IEnumerable<IPaymentGatewaySimulator> simulators,
    IBillingService billingService,
    IBillingRepository billing,
    BillingMaintenance maintenance,
    ICurrentUser currentUser,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<SimulatePaymentRequest> simulateValidator) : IDevBillingTools
{
    public async Task<PaymentDto> SimulateAsync(Guid paymentId, SimulatePaymentRequest request, CancellationToken ct)
    {
        await simulateValidator.ValidateAndThrowAsync(request, ct);
        var simulator = simulators.FirstOrDefault()
            ?? throw new AppException("BILL_SIMULATOR_UNAVAILABLE", "Chỉ cổng giả lập (Payments:Gateway = Fake) mới giả lập được.");
        var payment = await billing.GetPaymentDetailsAsync(paymentId, ct)
            ?? throw new NotFoundException("BILL_PAYMENT_NOT_FOUND", "Không tìm thấy thanh toán.");

        var fields = simulator.BuildNotification(paymentId, request.Amount ?? payment.Payment.Amount, request.Result == "success");
        await billingService.HandleGatewayNotificationAsync(fields, ct);
        return BillingMapper.ToDto((await billing.GetPaymentDetailsAsync(paymentId, ct))!);
    }

    /// <summary>Gói trả phí đang dùng của người gọi hết hạn ngay, rồi chạy việc đưa gói hết hạn về Free.</summary>
    public async Task<SubscriptionDto> ExpireMySubscriptionNowAsync(CancellationToken ct)
    {
        var me = currentUser.UserId!.Value;
        await locks.RunAsync(BillingLocks.User(me), async c =>
        {
            var current = (await billing.GetSubscriptionsForUpdateAsync(me, SubscriptionStatus.Active, c)).FirstOrDefault();
            if (current?.EndAt is null)
            {
                throw new ConflictException("BILL_NO_PAID_SUBSCRIPTION", "Gói đang dùng không có hạn để cho hết hạn.");
            }

            current.EndAt = clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
            await unitOfWork.SaveChangesAsync(c);
        }, ct);

        await locks.RunAsync(BillingLocks.User(Guid.Empty), maintenance.ExpireSubscriptionsAsync, ct);
        return await billingService.GetMySubscriptionAsync(ct);
    }
}
