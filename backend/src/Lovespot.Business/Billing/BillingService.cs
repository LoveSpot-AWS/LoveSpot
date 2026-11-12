using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;
using Microsoft.Extensions.Logging;

namespace Lovespot.Business.Billing;

public interface IBillingService
{
    Task<IReadOnlyList<PackageDto>> ListPackagesAsync(CancellationToken ct);
    Task<SubscriptionDto> GetMySubscriptionAsync(CancellationToken ct);
    Task<PageResult<SubscriptionDto>> ListMySubscriptionsAsync(PageQuery page, CancellationToken ct);
    Task<CheckoutDto> CheckoutAsync(CheckoutRequest request, CancellationToken ct);
    Task<CheckoutDto> RetryAsync(Guid paymentId, CancellationToken ct);
    Task<PaymentDto> GetMyPaymentAsync(Guid paymentId, CancellationToken ct);
    Task<PageResult<PaymentDto>> ListMyPaymentsAsync(PageQuery page, CancellationToken ct);
    Task<GatewayAckDto> HandleGatewayNotificationAsync(IReadOnlyDictionary<string, string> fields, CancellationToken ct);
}

/// <summary>UC-AI-04 Mua, nâng cấp gói; UC-AI-05 Thanh toán lại; ghi nhận kết quả từ cổng (BR-AI-08).</summary>
public sealed class BillingService(
    ICurrentUser currentUser,
    IBillingRepository billing,
    ISystemSettings settings,
    IPaymentGateway gateway,
    PaymentProcessor processor,
    IExclusiveLock locks,
    IAuditActorScope auditScope,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<PageQuery> pageValidator,
    ILogger<BillingService> logger) : IBillingService
{
    /// <summary>
    /// Gói đang bán cho người dùng (BR-AI-07); Guest xem được. Gói Free hiện để so sánh, không mua được.
    /// BR-AI-18: chưa bán gói (billing.sales_enabled = false) thì danh sách rỗng.
    /// </summary>
    public async Task<IReadOnlyList<PackageDto>> ListPackagesAsync(CancellationToken ct)
    {
        if (!await SalesEnabledAsync(ct))
        {
            return [];
        }

        var freeId = await FreePackageIdAsync(ct);
        return (await billing.ListPackagesAsync(PackageTarget.User, activeOnly: true, ct))
            .Select(p => BillingMapper.ToDto(p, freeId))
            .ToList();
    }

    /// <summary>
    /// Gói đang dùng. Với chuỗi gia hạn (BR-AI-12), startAt là ngày bắt đầu của lần mua đầu tiên trong chuỗi
    /// (dòng đang active chỉ giữ khoảng thời gian của lần gia hạn gần nhất); lịch sử gói giữ khoảng của từng lần.
    /// </summary>
    public async Task<SubscriptionDto> GetMySubscriptionAsync(CancellationToken ct)
    {
        var me = RequireMember();
        var current = await billing.GetSubscriptionWithPackageAsync(me, SubscriptionStatus.Active, ct)
            ?? throw new NotFoundException("BILL_NO_SUBSCRIPTION", "Tài khoản chưa có gói.");
        var dto = BillingMapper.ToDto(current.Subscription, current.Package, await FreePackageIdAsync(ct));
        if (current.Subscription.EndAt is null)
        {
            return dto;
        }

        var samePackage = await billing.GetSubscriptionsOfPackageForUpdateAsync(me, current.Package.Id, ct);
        var active = samePackage.First(s => s.Id == current.Subscription.Id);
        var paidIds = await billing.GetSubscriptionIdsWithPaymentAsync(
            samePackage.Select(s => s.Id).ToList(), PaymentStatus.Success, ct);
        return dto with { StartAt = RenewalChain.Build(samePackage, active, paidIds)[0].StartAt };
    }

    /// <summary>Lịch sử gói; đăng ký đang chờ thanh toán không hiện (xem lịch sử thanh toán).</summary>
    public async Task<PageResult<SubscriptionDto>> ListMySubscriptionsAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var me = RequireMember();
        var freeId = await FreePackageIdAsync(ct);
        var rows = await billing.ListSubscriptionsAsync(me, SubscriptionStatus.Pending, page.Skip, page.Take, ct);
        return page.ToResult(rows, r => BillingMapper.ToDto(r.Subscription, r.Package, freeId));
    }

    /// <summary>
    /// BR-AI-08: tạo đăng ký pending và thanh toán pending, giá chốt vào payments.amount; trả trang thanh toán của cổng.
    /// Đang có thanh toán chờ kết quả thì chưa tạo thêm (BILL_PAYMENT_IN_PROGRESS). Đăng ký pending cũ chưa thanh toán
    /// thì hủy. BR-AI-11: tài khoản Shop không mua gói.
    /// </summary>
    public async Task<CheckoutDto> CheckoutAsync(CheckoutRequest request, CancellationToken ct)
    {
        var me = RequireMember();
        await EnsureSalesEnabledAsync(ct);
        Subscription subscription = null!;
        Payment payment = null!;
        Package package = null!;

        await locks.RunAsync(BillingLocks.User(me), async c =>
        {
            package = await GetPurchasableAsync(request.PackageId, c);
            await EnsureNoPendingPaymentAsync(me, c);

            foreach (var old in await billing.GetSubscriptionsForUpdateAsync(me, SubscriptionStatus.Pending, c))
            {
                old.Status = SubscriptionStatus.Cancelled;
            }

            var now = clock.GetUtcNow().UtcDateTime;
            subscription = new Subscription
            {
                UserId = me,
                PackageId = package.Id,
                StartAt = now,
                Status = SubscriptionStatus.Pending,
                CreatedAt = now,
            };
            billing.AddSubscription(subscription);
            payment = NewPayment(me, subscription.Id, package.Price, now);
            billing.AddPayment(payment);
        }, ct);

        return await StartGatewayCheckoutAsync(payment, subscription, package, ct);
    }

    /// <summary>UC-AI-05, BR-AI-08: thanh toán thất bại thì tạo thanh toán mới trên cùng đăng ký, theo giá hiện hành.</summary>
    public async Task<CheckoutDto> RetryAsync(Guid paymentId, CancellationToken ct)
    {
        var me = RequireMember();
        await EnsureSalesEnabledAsync(ct);
        Subscription subscription = null!;
        Payment payment = null!;
        Package package = null!;

        await locks.RunAsync(BillingLocks.User(me), async c =>
        {
            var failed = await billing.GetPaymentForUpdateAsync(paymentId, c);
            if (failed is null || failed.UserId != me)
            {
                throw PaymentNotFound();
            }

            subscription = await billing.GetSubscriptionForUpdateAsync(failed.SubscriptionId, c) ?? throw PaymentNotFound();
            if (failed.Status != PaymentStatus.Failed || subscription.Status != SubscriptionStatus.Pending)
            {
                throw new ConflictException("BILL_PAYMENT_NOT_RETRYABLE", "Chỉ thanh toán lại được giao dịch thất bại của gói đang chờ.");
            }

            package = await GetPurchasableAsync(subscription.PackageId, c);
            await EnsureNoPendingPaymentAsync(me, c);

            payment = NewPayment(me, subscription.Id, package.Price, clock.GetUtcNow().UtcDateTime);
            billing.AddPayment(payment);
        }, ct);

        return await StartGatewayCheckoutAsync(payment, subscription, package, ct);
    }

    /// <summary>Trang quay về từ cổng hỏi trạng thái; kết quả chỉ đổi khi cổng báo (IPN).</summary>
    public async Task<PaymentDto> GetMyPaymentAsync(Guid paymentId, CancellationToken ct)
    {
        var me = RequireMember();
        var details = await billing.GetPaymentDetailsAsync(paymentId, ct);
        return details is not null && details.Payment.UserId == me ? BillingMapper.ToDto(details) : throw PaymentNotFound();
    }

    public async Task<PageResult<PaymentDto>> ListMyPaymentsAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var me = RequireMember();
        var rows = await billing.ListPaymentsAsync(me, null, page.Skip, page.Take, ct);
        return page.ToResult(rows, BillingMapper.ToDto);
    }

    /// <summary>
    /// Cổng báo kết quả (IPN). Chữ ký sai thì từ chối. BR-AI-08: chạy dưới khóa của payment; báo lại lần nữa thì không đổi gì.
    /// Nhật ký ghi người thay đổi là cổng thanh toán (BR-ADM-03).
    /// </summary>
    public async Task<GatewayAckDto> HandleGatewayNotificationAsync(
        IReadOnlyDictionary<string, string> fields, CancellationToken ct)
    {
        var notification = gateway.VerifyNotification(fields)
            ?? throw new AppException("BILL_INVALID_SIGNATURE", "Thông báo từ cổng thanh toán không hợp lệ.");
        auditScope.ActAsPaymentGateway();

        try
        {
            await locks.RunAsync(BillingLocks.Payment(notification.PaymentId), async c =>
            {
                var payment = await billing.GetPaymentForUpdateAsync(notification.PaymentId, c) ?? throw PaymentNotFound();
                await processor.ApplyAsync(
                    payment, notification.GatewayTxnId, notification.Amount, notification.Success,
                    clock.GetUtcNow().UtcDateTime, c);
            }, ct);
        }
        // BR-AI-08: mã giao dịch đã gắn với một thanh toán khác; không ghi nhận lần hai.
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ix_payments_gateway_txn_id")
        {
            logger.LogWarning("Mã giao dịch {TxnId} đã được ghi nhận cho thanh toán khác.", notification.GatewayTxnId);
        }

        return new GatewayAckDto(true);
    }

    // ---------- Phụ ----------

    private Payment NewPayment(Guid userId, Guid subscriptionId, int amount, DateTime now) => new()
    {
        UserId = userId,
        SubscriptionId = subscriptionId,
        Amount = amount,
        Gateway = gateway.Name,
        Status = PaymentStatus.Pending,
        CreatedAt = now,
    };

    /// <summary>Gọi cổng sau khi đã lưu thanh toán; cổng lỗi thì thanh toán thất bại, người dùng thanh toán lại.</summary>
    private async Task<CheckoutDto> StartGatewayCheckoutAsync(
        Payment payment, Subscription subscription, Package package, CancellationToken ct)
    {
        PaymentCheckout checkout;
        try
        {
            checkout = await gateway.CreateCheckoutAsync(payment.Id, payment.Amount, $"Lovespot - {package.Name}", ct);
        }
        catch (Exception ex) when (ex is NotSupportedException or HttpRequestException)
        {
            logger.LogError(ex, "Không tạo được giao dịch ở cổng cho thanh toán {PaymentId}.", payment.Id);
            payment.Status = PaymentStatus.Failed;
            await unitOfWork.SaveChangesAsync(ct);
            throw new AppException("BILL_GATEWAY_UNAVAILABLE", "Cổng thanh toán đang không dùng được, thử lại sau.", 503);
        }

        if (checkout.GatewayTxnId is { } txnId)
        {
            payment.GatewayTxnId = txnId;
            await unitOfWork.SaveChangesAsync(ct);
        }

        return new CheckoutDto(payment.Id, subscription.Id, payment.Amount, checkout.RedirectUrl);
    }

    /// <summary>Gói đang bán cho người dùng, giá lớn hơn 0, không phải gói Free (BR-AI-07).</summary>
    private async Task<Package> GetPurchasableAsync(int packageId, CancellationToken ct)
    {
        var package = await billing.GetPackageAsync(packageId, ct);
        var freeId = await FreePackageIdAsync(ct);
        if (package is null || !BillingMapper.ToDto(package, freeId).Purchasable)
        {
            throw new AppException("BILL_PACKAGE_NOT_AVAILABLE", "Gói không tồn tại hoặc không bán.");
        }

        return package;
    }

    private async Task EnsureNoPendingPaymentAsync(Guid userId, CancellationToken ct)
    {
        var pending = await billing.ListPaymentsAsync(userId, PaymentStatus.Pending, 0, 1, ct);
        if (pending.Count > 0)
        {
            throw new ConflictException(
                "BILL_PAYMENT_IN_PROGRESS", "Bạn đang có một thanh toán chờ kết quả.",
                new Dictionary<string, object?> { ["paymentId"] = pending[0].Payment.Id });
        }
    }

    /// <summary>BR-AI-11: tài khoản Shop không có gói. Staff, Admin không mua gói.</summary>
    private Guid RequireMember() => currentUser.Role switch
    {
        Roles.Member => currentUser.UserId!.Value,
        Roles.Shop => throw new ForbiddenException("BILL_SHOP_NOT_ALLOWED", "Tài khoản Shop không dùng gói."),
        _ => throw new ForbiddenException("BILL_MEMBER_ONLY", "Chức năng chỉ dành cho Member."),
    };

    private Task<int> FreePackageIdAsync(CancellationToken ct) => settings.GetRequiredAsync<int>(SettingKeys.FreePackageId, ct);

    /// <summary>BR-AI-18: chưa đặt tham số thì coi như chưa bán gói.</summary>
    private Task<bool> SalesEnabledAsync(CancellationToken ct) => settings.GetOptionalAsync<bool>(SettingKeys.SalesEnabled, ct);

    /// <summary>
    /// BR-AI-18: giai đoạn miễn phí không mua gói, không thanh toán lại. IPN, đối soát, hoàn tiền vẫn chạy để xử lý
    /// giao dịch cũ.
    /// </summary>
    private async Task EnsureSalesEnabledAsync(CancellationToken ct)
    {
        if (!await SalesEnabledAsync(ct))
        {
            throw new ForbiddenException("BILL_SALES_DISABLED", "Lovespot đang miễn phí, hiện chưa bán gói.");
        }
    }

    private static NotFoundException PaymentNotFound() => new("BILL_PAYMENT_NOT_FOUND", "Không tìm thấy thanh toán.");
}
