using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Moderation.

public sealed class ViolationTypeConfiguration : IEntityTypeConfiguration<ViolationType>
{
    public void Configure(EntityTypeBuilder<ViolationType> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.Name).IsUnique();
    }
}

public sealed class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Reason).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ReporterId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.HandledBy);

        // Hàng đợi báo cáo cho Staff; các báo cáo về cùng một đối tượng; báo cáo của một người.
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => new { x.TargetType, x.TargetId });
        builder.HasIndex(x => x.ReporterId);
        builder.HasIndex(x => x.HandledBy);

        // BR-MOD-14: báo cáo của người dùng phải có người báo cáo; cờ của hệ thống thì không.
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_reports_reporter", "source <> 'user' OR reporter_id IS NOT NULL");
            // BR-MOD-16: xử lý hoặc bác báo cáo thì bắt buộc ghi chú kết quả.
            t.HasCheckConstraint("ck_reports_resolution_note", "status = 'open' OR resolution_note IS NOT NULL");
        });
    }
}

public sealed class UserSanctionConfiguration : IEntityTypeConfiguration<UserSanction>
{
    public void Configure(EntityTypeBuilder<UserSanction> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Reason).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<ViolationType>().WithMany().HasForeignKey(x => x.ViolationTypeId);
        builder.HasOne<Report>().WithMany().HasForeignKey(x => x.ReportId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.IssuedBy);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.LiftedBy);

        // Bàn giao (quyết định "Đếm vi phạm"), BR-MOD-06: đếm vi phạm bằng truy vấn trên (user_id, type).
        builder.HasIndex(x => new { x.UserId, x.Type });

        // Việc định kỳ tự mở khóa khi hết hạn (BR-MOD-08).
        builder.HasIndex(x => new { x.Type, x.EndAt });

        // BR-MOD-07: đã gỡ thì phải có loại gỡ (Xử sai hoặc Gỡ sớm), chưa gỡ thì không có.
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_user_sanctions_lift_type",
            "(lifted_at IS NULL) = (lift_type IS NULL) AND (lift_type IS NULL OR lift_type IN ('wrong_decision', 'early_lift'))"));
        builder.HasIndex(x => x.ReportId);
        builder.HasIndex(x => x.ViolationTypeId);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_user_sanctions_period", "end_at IS NULL OR end_at > start_at");
            // BR-MOD-07: gỡ sớm thì ghi thời điểm, người gỡ và lý do.
            t.HasCheckConstraint(
                "ck_user_sanctions_lift",
                "lifted_at IS NULL OR (lifted_by IS NOT NULL AND lift_reason IS NOT NULL)");
        });
    }
}

public sealed class AppealConfiguration : IEntityTypeConfiguration<Appeal>
{
    public void Configure(EntityTypeBuilder<Appeal> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Content).IsRequired();
        builder.HasOne<UserSanction>().WithMany().HasForeignKey(x => x.SanctionId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.HandledBy);

        // BR-MOD-13: đếm số lần kháng nghị của một xử phạt.
        builder.HasIndex(x => x.SanctionId);
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => x.UserId);

        // BR-MOD-16: từ chối kháng nghị thì bắt buộc ghi lý do.
        builder.ToTable(t => t.HasCheckConstraint("ck_appeals_response", "status <> 'rejected' OR response IS NOT NULL"));
    }
}
