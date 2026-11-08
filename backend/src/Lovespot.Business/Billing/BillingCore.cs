using Lovespot.Business.Common;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;
using Microsoft.Extensions.Logging;

namespace Lovespot.Business.Billing;

/// <summary>
/// Khóa advisory của Billing. Thứ tự lấy khóa luôn là payment rồi tới người dùng, để không deadlock.
/// </summary>
public static class BillingLocks
{
    public static long Payment(Guid paymentId) => PairLock.Key("billing-payment", paymentId, paymentId);

    public static long User(Guid userId) => PairLock.Key("billing-user", userId, userId);
}

/// <summary>Đổi gói đang dùng của người dùng. Chỉ gọi bên trong transaction (đã giữ khóa người dùng).</summary>
public sealed class SubscriptionLifecycle(
    IBillingRepository billing,
    ISystemSettings settings,
    IUnitOfWork unitOfWork)
{
    /// <summary>
    /// Kích hoạt đăng ký đã thanh toán (BR-AI-12). Mỗi thanh toán ứng với một dòng subscriptions, và [start_at, end_at]
    /// của dòng là đúng khoảng thời gian lần thanh toán đó mua:
    /// mua lại đúng gói đang dùng (gia hạn) thì khoảng mới nối tiếp: start_at = end_at của dòng đang dùng, thời hạn cộng dồn;
    /// gói khác thì có hiệu lực ngay. Dòng đang dùng (kể cả Free) chuyển cancelled, phần còn lại không hoàn (BR-AI-09).
    /// </summary>
    public async Task ActivateAsync(Subscription subscription, Package package, DateTime now, CancellationToken ct)
    {
        var start = now;
        foreach (var current in await billing.GetSubscriptionsForUpdateAsync(subscription.UserId, SubscriptionStatus.Active, ct))
        {
            if (current.PackageId == subscription.PackageId
                && current.EndAt is { } currentEnd && currentEnd > now
                && package.DurationDays is not null)
            {
                start = currentEnd;
            }

            current.Status = SubscriptionStatus.Cancelled;
        }

        // ux_subscriptions_user_active: gói cũ phải rời active trước khi gói mới thành active.
        await unitOfWork.SaveChangesAsync(ct);

        subscription.Status = SubscriptionStatus.Active;
        subscription.StartAt = start;
        subscription.EndAt = package.DurationDays is { } days ? start.AddDays(days) : null;
    }

    /// <summary>BR-AI-03: về gói Free (gói đang active, nếu có, phải đã rời active và đã lưu).</summary>
    public async Task AssignFreeAsync(Guid userId, DateTime now, CancellationToken ct)
    {
        var freeId = await settings.GetRequiredAsync<int>(SettingKeys.FreePackageId, ct);
        var free = await billing.GetPackageAsync(freeId, ct)
            ?? throw new AppException("SYS_SETTING_MISSING", "Không tìm thấy gói Free đã cấu hình.", statusCode: 500);
        billing.AddSubscription(new Subscription
        {
            UserId = userId,
            PackageId = free.Id,
            StartAt = now,
            EndAt = free.DurationDays is { } days ? now.AddDays(days) : null,
            Status = SubscriptionStatus.Active,
            CreatedAt = now,
        });
    }
}

/// <summary>Ghi nhận kết quả của một thanh toán, từ thông báo của cổng hoặc từ việc tra lại cổng.</summary>
public sealed class PaymentProcessor(
    IBillingRepository billing,
    SubscriptionLifecycle lifecycle,
    IExclusiveLock locks,
    ILogger<PaymentProcessor> logger)
{
    /// <summary>
    /// BR-AI-08: mỗi giao dịch chỉ ghi nhận một lần; thanh toán đã có kết quả thì bỏ qua. Số tiền cổng báo phải bằng
    /// số tiền đã chốt lúc tạo thanh toán, lệch thì thất bại. Thành công thì kích hoạt gói (BR-AI-12).
    /// Gọi bên trong transaction đã giữ khóa payment; hàm tự lấy thêm khóa người dùng.
    /// </summary>
    public async Task ApplyAsync(
        Payment payment, string? gatewayTxnId, int amount, bool success, DateTime now, CancellationToken ct)
    {
        if (payment.Status != PaymentStatus.Pending)
        {
            return;
        }

        await locks.LockAsync(BillingLocks.User(payment.UserId), ct);
        if (gatewayTxnId is not null)
        {
            payment.GatewayTxnId = gatewayTxnId;
        }

        if (!success)
        {
            payment.Status = PaymentStatus.Failed;
            return;
        }

        if (amount != payment.Amount)
        {
            logger.LogWarning(
                "Thanh toán {PaymentId}: cổng báo {Amount}, đã chốt {Expected}; đánh dấu thất bại.",
                payment.Id, amount, payment.Amount);
            payment.Status = PaymentStatus.Failed;
            return;
        }

        payment.Status = PaymentStatus.Success;
        payment.PaidAt = now;

        var subscription = await billing.GetSubscriptionForUpdateAsync(payment.SubscriptionId, ct);
        if (subscription is not { Status: SubscriptionStatus.Pending })
        {
            // Không xảy ra theo luồng bình thường (đăng ký chỉ rời pending khi có thanh toán thành công). Ghi lại để đối soát.
            logger.LogWarning("Thanh toán {PaymentId} thành công nhưng đăng ký không còn pending.", payment.Id);
            return;
        }

        var package = await billing.GetPackageAsync(subscription.PackageId, ct)
            ?? throw new InvalidOperationException($"Không tìm thấy gói {subscription.PackageId}.");
        await lifecycle.ActivateAsync(subscription, package, now, ct);
    }
}

/// <summary>Việc định kỳ của Billing; chạy bên trong transaction của việc định kỳ.</summary>
public sealed class BillingMaintenance(
    IBillingRepository billing,
    SubscriptionLifecycle lifecycle,
    PaymentProcessor processor,
    IPaymentGateway gateway,
    ISystemSettings settings,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private const int BatchSize = 100;

    /// <summary>UC-AI-07, BR-AI-03: gói trả phí quá hạn chuyển expired, người dùng về gói Free.</summary>
    public async Task<int> ExpireSubscriptionsAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var due = await billing.GetEndedBeforeForUpdateAsync(SubscriptionStatus.Active, now, BatchSize, ct);
        foreach (var subscription in due)
        {
            await locks.LockAsync(BillingLocks.User(subscription.UserId), ct);
            subscription.Status = SubscriptionStatus.Expired;
            await unitOfWork.SaveChangesAsync(ct);
            await lifecycle.AssignFreeAsync(subscription.UserId, now, ct);
        }

        return due.Count;
    }

    /// <summary>
    /// BR-AI-14: thanh toán chờ quá thời hạn (mặc định 30 phút) thì hỏi lại cổng; cổng không báo thành công thì thất bại.
    /// </summary>
    public async Task<int> FailStalePaymentsAsync(CancellationToken ct)
    {
        var minutes = await settings.GetRequiredAsync<int>(SettingKeys.PendingPaymentTimeoutMinutes, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var stale = await billing.GetPaymentsCreatedBeforeAsync(PaymentStatus.Pending, now.AddMinutes(-minutes), BatchSize, ct);

        foreach (var row in stale)
        {
            await locks.LockAsync(BillingLocks.Payment(row.Id), ct);
            var payment = await billing.GetPaymentForUpdateAsync(row.Id, ct);
            if (payment is null)
            {
                continue;
            }

            var result = await gateway.QueryAsync(payment.Id, ct);
            var success = result.Status == GatewayTxnStatus.Success;
            await processor.ApplyAsync(payment, result.GatewayTxnId, result.Amount ?? 0, success, now, ct);
        }

        return stale.Count;
    }
}

internal static class BillingMapper
{
    public static PackageDto ToDto(Package p, int freePackageId) => new(
        p.Id, p.Name, p.Price, p.DurationDays, p.AiQuota, p.IsActive, p.Id == freePackageId,
        p.IsActive && p.Price > 0 && p.Id != freePackageId && p.Target == PackageTarget.User);

    public static SubscriptionDto ToDto(Subscription s, Package p, int freePackageId) => new(
        s.Id, ToDto(p, freePackageId), Naming.ToSnakeCase(s.Status.ToString()), s.StartAt, s.EndAt, s.CreatedAt);

    public static PaymentDto ToDto(PaymentDetails d) => new(
        d.Payment.Id, d.Subscription.Id, d.Package.Id, d.Package.Name, d.Payment.Amount, d.Payment.Gateway,
        d.Payment.GatewayTxnId, Naming.ToSnakeCase(d.Payment.Status.ToString()), d.Payment.PaidAt, d.Payment.RefundedAt,
        d.Payment.CreatedAt);
}
