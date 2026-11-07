using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Messaging. Unique cặp direct không phân biệt thứ tự viết bằng SQL trong migration Messaging.

public sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.User1Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.User2Id);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId);

        // BR-MSG-04: mỗi khách một cuộc trò chuyện với mỗi Shop.
        builder.HasIndex(x => new { x.User1Id, x.ShopId })
            .IsUnique()
            .HasFilter("type = 'shop'")
            .HasDatabaseName("ux_conversations_customer_shop");

        // Danh sách cuộc trò chuyện của một người hoặc một Shop, mới nhất trước.
        builder.HasIndex(x => new { x.User1Id, x.LastMessageAt });
        builder.HasIndex(x => new { x.User2Id, x.LastMessageAt });
        builder.HasIndex(x => new { x.ShopId, x.LastMessageAt });

        // direct: hai người dùng, không có Shop. shop: khách ở user1_id, Shop ở shop_id, user2_id để trống.
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_conversations_participants",
            "(type = 'direct' AND user2_id IS NOT NULL AND shop_id IS NULL AND user1_id <> user2_id)"
            + " OR (type = 'shop' AND shop_id IS NOT NULL AND user2_id IS NULL)"));
    }
}

public sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Content).IsRequired();
        builder.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.SenderId);

        // Phân trang theo con trỏ trong một cuộc trò chuyện (tài liệu kiến trúc, mục 4).
        builder.HasIndex(x => new { x.ConversationId, x.CreatedAt, x.Id });
        builder.HasIndex(x => x.SenderId);
    }
}
