using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Notifications.

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RecipientId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId);

        // Danh sách thông báo phân trang theo con trỏ (tài liệu kiến trúc, mục 4) và đếm chưa đọc.
        builder.HasIndex(x => new { x.RecipientId, x.CreatedAt, x.Id });
        builder.HasIndex(x => x.RecipientId)
            .HasFilter("read_at IS NULL")
            .HasDatabaseName("ix_notifications_recipient_unread");
        builder.HasIndex(x => x.ActorId);
    }
}
