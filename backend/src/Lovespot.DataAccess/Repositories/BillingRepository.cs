using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Truy cập packages, subscriptions, payments.</summary>
public interface IBillingRepository
{
    Task<Package?> GetPackageAsync(int id, CancellationToken ct);

    void AddSubscription(Subscription subscription);

    Task<bool> HasPaymentWithStatusAsync(Guid userId, PaymentStatus status, CancellationToken ct);
}

public sealed class BillingRepository(AppDbContext db) : IBillingRepository
{
    public Task<Package?> GetPackageAsync(int id, CancellationToken ct) =>
        db.Packages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);

    public void AddSubscription(Subscription subscription) => db.Subscriptions.Add(subscription);

    public Task<bool> HasPaymentWithStatusAsync(Guid userId, PaymentStatus status, CancellationToken ct) =>
        db.Payments.AnyAsync(p => p.UserId == userId && p.Status == status, ct);
}
