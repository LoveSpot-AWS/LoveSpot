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

        // BR-AI-02: đếm số lần gọi của một người từ 0 giờ giờ Việt Nam.
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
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
