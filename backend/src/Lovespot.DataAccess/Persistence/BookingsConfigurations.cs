using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Bookings.

public sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CancelReason).HasMaxLength(1000);
        builder.Property(x => x.Note).HasMaxLength(1000);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId);
        builder.HasOne<PlanItem>().WithMany().HasForeignKey(x => x.PlanItemId);

        // BR-BKG-10: mỗi chặng plan có tối đa một đơn còn hiệu lực; đơn bị hủy hoặc bị Shop từ chối thì chặng được đặt lại.
        builder.HasIndex(x => x.PlanItemId)
            .IsUnique()
            .HasFilter("plan_item_id IS NOT NULL AND status NOT IN ('cancelled', 'rejected')")
            .HasDatabaseName("ux_bookings_plan_item_open");

        // Đơn của tôi, đơn của quán; việc định kỳ tự đóng đơn pending quá giờ (BR-BKG-09).
        builder.HasIndex(x => new { x.UserId, x.BookingTime });
        builder.HasIndex(x => new { x.ShopId, x.BookingTime });
        builder.HasIndex(x => new { x.Status, x.BookingTime });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_bookings_party_size", "party_size > 0");
            t.HasCheckConstraint("ck_bookings_deposit_amount", "deposit_amount >= 0");
            // Đơn cancelled luôn ghi ai hủy; đơn khác không có.
            t.HasCheckConstraint("ck_bookings_cancelled_by", "(status = 'cancelled') = (cancelled_by IS NOT NULL)");
            // BR-BKG-14: Shop hủy đơn bắt buộc nhập lý do.
            t.HasCheckConstraint("ck_bookings_shop_cancel_reason", "cancelled_by IS DISTINCT FROM 'shop' OR cancel_reason IS NOT NULL");
        });
    }
}
