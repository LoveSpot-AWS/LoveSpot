using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module AiPlans.

public sealed class AiRequestConfiguration : IEntityTypeConfiguration<AiRequest>
{
    public void Configure(EntityTypeBuilder<AiRequest> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Prompt).IsRequired();
        builder.Property(x => x.Response).HasColumnType("jsonb");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.Property(x => x.ClientIpHash).HasMaxLength(64);
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_ai_requests_user_or_client_ip", "user_id IS NOT NULL OR client_ip_hash IS NOT NULL"));

        // BR-AI-02: đếm số lần gọi của một người từ 0 giờ giờ Việt Nam; BR-AI-19: của một IP Guest.
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
        builder.HasIndex(x => new { x.ClientIpHash, x.CreatedAt }).HasFilter("client_ip_hash IS NOT NULL");
    }
}

public sealed class AiChatConversationConfiguration : IEntityTypeConfiguration<AiChatConversation>
{
    public void Configure(EntityTypeBuilder<AiChatConversation> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
    }
}

public sealed class AiChatMessageConfiguration : IEntityTypeConfiguration<AiChatMessage>
{
    public void Configure(EntityTypeBuilder<AiChatMessage> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Content).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.PlaceIds).HasColumnType("uuid[]");
        builder.HasOne<AiChatConversation>().WithMany().HasForeignKey(x => x.ConversationId);
        builder.HasOne<AiRequest>().WithMany().HasForeignKey(x => x.AiRequestId);
        builder.HasIndex(x => new { x.ConversationId, x.CreatedAt });
        builder.HasIndex(x => x.AiRequestId);
    }
}

public sealed class DatePlanConfiguration : IEntityTypeConfiguration<DatePlan>
{
    public void Configure(EntityTypeBuilder<DatePlan> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy);
        builder.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId);
        builder.HasIndex(x => x.CreatedBy);
        builder.HasIndex(x => x.CoupleId);
    }
}

public sealed class PlanItemConfiguration : IEntityTypeConfiguration<PlanItem>
{
    public void Configure(EntityTypeBuilder<PlanItem> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<DatePlan>().WithMany().HasForeignKey(x => x.PlanId);
        builder.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId);
        builder.HasIndex(x => new { x.PlanId, x.SortOrder });
        builder.HasIndex(x => x.PlaceId);
    }
}
