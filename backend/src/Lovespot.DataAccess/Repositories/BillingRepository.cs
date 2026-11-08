using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

public sealed record SubscriptionWithPackage(Subscription Subscription, Package Package);

/// <summary>Một thanh toán kèm đăng ký, gói và người mua.</summary>
public sealed record PaymentDetails(Payment Payment, Subscription Subscription, Package Package, User User);

/// <summary>Truy cập packages, subscriptions, payments. Điều kiện nghiệp vụ (trạng thái, mốc thời gian) truyền xuống.</summary>
public interface IBillingRepository
{
    // ---------- Gói ----------

    Task<Package?> GetPackageAsync(int id, CancellationToken ct);

    Task<Package?> GetPackageForUpdateAsync(int id, CancellationToken ct);

    /// <summary>Gói theo đối tượng (null là mọi đối tượng); <paramref name="activeOnly"/> chỉ lấy gói đang bán.</summary>
    Task<IReadOnlyList<Package>> ListPackagesAsync(PackageTarget? target, bool activeOnly, CancellationToken ct);

    void AddPackage(Package package);

    // ---------- Đăng ký gói ----------

    void AddSubscription(Subscription subscription);

    Task<Subscription?> GetSubscriptionForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Đăng ký có trạng thái cho trước của người dùng, có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Subscription>> GetSubscriptionsForUpdateAsync(
        Guid userId, SubscriptionStatus status, CancellationToken ct);

    /// <summary>Mọi đăng ký của người dùng với một gói, có theo dõi thay đổi (dựng chuỗi gia hạn).</summary>
    Task<IReadOnlyList<Subscription>> GetSubscriptionsOfPackageForUpdateAsync(Guid userId, int packageId, CancellationToken ct);

    Task<SubscriptionWithPackage?> GetSubscriptionWithPackageAsync(
        Guid userId, SubscriptionStatus status, CancellationToken ct);

    /// <summary>Lịch sử đăng ký của người dùng, mới nhất trước, bỏ qua trạng thái <paramref name="excluded"/>.</summary>
    Task<IReadOnlyList<SubscriptionWithPackage>> ListSubscriptionsAsync(
        Guid userId, SubscriptionStatus excluded, int skip, int take, CancellationToken ct);

    /// <summary>Đăng ký có trạng thái cho trước và end_at trước <paramref name="before"/>, có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Subscription>> GetEndedBeforeForUpdateAsync(
        SubscriptionStatus status, DateTime before, int take, CancellationToken ct);

    // ---------- Thanh toán ----------

    void AddPayment(Payment payment);

    Task<Payment?> GetPaymentForUpdateAsync(Guid id, CancellationToken ct);

    Task<PaymentDetails?> GetPaymentDetailsAsync(Guid id, CancellationToken ct);

    /// <summary>Thanh toán, mới nhất trước; lọc theo người mua và trạng thái nếu có.</summary>
    Task<IReadOnlyList<PaymentDetails>> ListPaymentsAsync(
        Guid? userId, PaymentStatus? status, int skip, int take, CancellationToken ct);

    Task<bool> HasPaymentWithStatusAsync(Guid userId, PaymentStatus status, CancellationToken ct);

    /// <summary>Thanh toán có trạng thái cho trước, tạo trước <paramref name="createdBefore"/>, cũ nhất trước.</summary>
    Task<IReadOnlyList<Payment>> GetPaymentsCreatedBeforeAsync(
        PaymentStatus status, DateTime createdBefore, int take, CancellationToken ct);

    /// <summary>Trong danh sách, những đăng ký có thanh toán ở trạng thái cho trước.</summary>
    Task<HashSet<Guid>> GetSubscriptionIdsWithPaymentAsync(
        IReadOnlyCollection<Guid> subscriptionIds, PaymentStatus status, CancellationToken ct);

    Task<bool> AnyPaymentOfSubscriptionAsync(Guid subscriptionId, PaymentStatus status, CancellationToken ct);
}

public sealed class BillingRepository(AppDbContext db) : IBillingRepository
{
    public Task<Package?> GetPackageAsync(int id, CancellationToken ct) =>
        db.Packages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Package?> GetPackageForUpdateAsync(int id, CancellationToken ct) =>
        db.Packages.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Package>> ListPackagesAsync(PackageTarget? target, bool activeOnly, CancellationToken ct) =>
        await db.Packages.AsNoTracking()
            .Where(p => (target == null || p.Target == target) && (!activeOnly || p.IsActive))
            .OrderBy(p => p.Price).ThenBy(p => p.Id)
            .ToListAsync(ct);

    public void AddPackage(Package package) => db.Packages.Add(package);

    public void AddSubscription(Subscription subscription) => db.Subscriptions.Add(subscription);

    public Task<Subscription?> GetSubscriptionForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Subscriptions.FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<Subscription>> GetSubscriptionsForUpdateAsync(
        Guid userId, SubscriptionStatus status, CancellationToken ct) =>
        await db.Subscriptions.Where(s => s.UserId == userId && s.Status == status).ToListAsync(ct);

    public async Task<IReadOnlyList<Subscription>> GetSubscriptionsOfPackageForUpdateAsync(
        Guid userId, int packageId, CancellationToken ct) =>
        await db.Subscriptions.Where(s => s.UserId == userId && s.PackageId == packageId).ToListAsync(ct);

    public Task<SubscriptionWithPackage?> GetSubscriptionWithPackageAsync(
        Guid userId, SubscriptionStatus status, CancellationToken ct) =>
        db.Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId && s.Status == status)
            .Join(db.Packages, s => s.PackageId, p => p.Id, (s, p) => new SubscriptionWithPackage(s, p))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<SubscriptionWithPackage>> ListSubscriptionsAsync(
        Guid userId, SubscriptionStatus excluded, int skip, int take, CancellationToken ct) =>
        await db.Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId && s.Status != excluded)
            .Join(db.Packages, s => s.PackageId, p => p.Id, (s, p) => new { s, p })
            .OrderByDescending(x => x.s.CreatedAt).ThenBy(x => x.s.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => new SubscriptionWithPackage(x.s, x.p))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Subscription>> GetEndedBeforeForUpdateAsync(
        SubscriptionStatus status, DateTime before, int take, CancellationToken ct) =>
        await db.Subscriptions
            .Where(s => s.Status == status && s.EndAt != null && s.EndAt < before)
            .OrderBy(s => s.EndAt)
            .Take(take)
            .ToListAsync(ct);

    public void AddPayment(Payment payment) => db.Payments.Add(payment);

    public Task<Payment?> GetPaymentForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Payments.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<PaymentDetails?> GetPaymentDetailsAsync(Guid id, CancellationToken ct) =>
        Details(db.Payments.AsNoTracking().Where(p => p.Id == id)).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<PaymentDetails>> ListPaymentsAsync(
        Guid? userId, PaymentStatus? status, int skip, int take, CancellationToken ct) =>
        await Details(db.Payments.AsNoTracking()
                .Where(p => (userId == null || p.UserId == userId) && (status == null || p.Status == status))
                .OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
                .Skip(skip)
                .Take(take))
            .ToListAsync(ct);

    public Task<bool> HasPaymentWithStatusAsync(Guid userId, PaymentStatus status, CancellationToken ct) =>
        db.Payments.AnyAsync(p => p.UserId == userId && p.Status == status, ct);

    public async Task<IReadOnlyList<Payment>> GetPaymentsCreatedBeforeAsync(
        PaymentStatus status, DateTime createdBefore, int take, CancellationToken ct) =>
        await db.Payments.AsNoTracking()
            .Where(p => p.Status == status && p.CreatedAt < createdBefore)
            .OrderBy(p => p.CreatedAt)
            .Take(take)
            .ToListAsync(ct);

    public async Task<HashSet<Guid>> GetSubscriptionIdsWithPaymentAsync(
        IReadOnlyCollection<Guid> subscriptionIds, PaymentStatus status, CancellationToken ct) =>
        (await db.Payments.AsNoTracking()
            .Where(p => subscriptionIds.Contains(p.SubscriptionId) && p.Status == status)
            .Select(p => p.SubscriptionId)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();

    public Task<bool> AnyPaymentOfSubscriptionAsync(Guid subscriptionId, PaymentStatus status, CancellationToken ct) =>
        db.Payments.AnyAsync(p => p.SubscriptionId == subscriptionId && p.Status == status, ct);

    /// <summary>Tài khoản đã xóa mềm vẫn hiện (giao dịch được giữ cho đối soát, BR-ACC-09).</summary>
    private IQueryable<PaymentDetails> Details(IQueryable<Payment> payments) =>
        payments
            .Join(db.Subscriptions, p => p.SubscriptionId, s => s.Id, (p, s) => new { p, s })
            .Join(db.Packages, x => x.s.PackageId, k => k.Id, (x, k) => new { x.p, x.s, k })
            .Join(db.Users.IgnoreQueryFilters(), x => x.p.UserId, u => u.Id, (x, u) => new PaymentDetails(x.p, x.s, x.k, u));
}
