using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Billing.

public sealed class PackageConfiguration : IEntityTypeConfiguration<Package>
{
    public void Configure(EntityTypeBuilder<Package> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => new { x.Target, x.IsActive });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_packages_price", "price >= 0");
            t.HasCheckConstraint("ck_packages_ai_quota", "ai_quota >= 0");
            t.HasCheckConstraint("ck_packages_duration", "duration_days IS NULL OR duration_days > 0");
        });
    }
}

public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Package>().WithMany().HasForeignKey(x => x.PackageId);

        // Gói đang dùng của một người; việc định kỳ tìm gói đến hạn (UC-AI-07).
        builder.HasIndex(x => new { x.UserId, x.Status });
        builder.HasIndex(x => new { x.Status, x.EndAt });

        // BR-AI-02, BR-AI-03 (Bàn giao: ràng buộc bổ sung): mỗi người tối đa một gói active; đổi gói thì gói cũ phải rời active trước.
        builder.HasIndex(x => x.UserId)
            .IsUnique()
            .HasFilter("status = 'active'")
            .HasDatabaseName("ux_subscriptions_user_active");
        builder.HasIndex(x => x.PackageId);
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Gateway).HasMaxLength(50).IsRequired();
        builder.Property(x => x.GatewayTxnId).HasMaxLength(100);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Subscription>().WithMany().HasForeignKey(x => x.SubscriptionId);

        // BR-AI-08: mỗi giao dịch từ cổng chỉ được ghi nhận một lần.
        builder.HasIndex(x => x.GatewayTxnId).IsUnique();

        // BR-ACC-06: tìm thanh toán pending của một người trước khi cho tự khóa, xóa tài khoản.
        builder.HasIndex(x => new { x.UserId, x.Status });
        builder.HasIndex(x => x.SubscriptionId);

        builder.ToTable(t => t.HasCheckConstraint("ck_payments_amount", "amount >= 0"));
    }
}
