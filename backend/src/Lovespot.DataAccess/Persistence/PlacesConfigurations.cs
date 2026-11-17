using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Places. Tên cột và giá trị enum trong HasFilter, HasCheckConstraint viết dạng snake_case
// vì đó là SQL chạy thẳng trên PostgreSQL.

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.Name).IsUnique();
    }
}

public sealed class PlaceConfiguration : IEntityTypeConfiguration<Place>
{
    public void Configure(EntityTypeBuilder<Place> builder)
    {
        builder.HasKey(x => x.Id);

        // BR-PLC-01: mã gốc của nguồn là duy nhất để nạp lại không trùng.
        builder.Property(x => x.ExternalId).HasMaxLength(100);
        builder.HasIndex(x => x.ExternalId).IsUnique();

        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Address).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Lat).HasPrecision(9, 6);
        builder.Property(x => x.Lng).HasPrecision(9, 6);
        builder.Property(x => x.OpenHours).HasColumnType("jsonb");
        builder.Property(x => x.Phone).HasMaxLength(20);
        builder.Property(x => x.DataProvider).HasMaxLength(PlaceDataProviders.MaxLength);
        builder.Property(x => x.RejectReason).HasMaxLength(1000);

        builder.HasOne(x => x.Category)
            .WithMany()
            .HasForeignKey(x => x.CategoryId);

        // Người đề xuất địa điểm (BR-PLC-02, BR-PLC-08); rỗng với địa điểm nạp từ bộ dữ liệu.
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy);

        builder.HasIndex(x => new { x.Status, x.CategoryId });
    }
}

public sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();

        // Cùng một loại thì không trùng tên.
        builder.HasIndex(x => new { x.Type, x.Name }).IsUnique();
    }
}

public sealed class PlaceTagConfiguration : IEntityTypeConfiguration<PlaceTag>
{
    public void Configure(EntityTypeBuilder<PlaceTag> builder)
    {
        builder.HasKey(x => new { x.PlaceId, x.TagId });
        builder.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId);
        builder.HasOne<Tag>().WithMany().HasForeignKey(x => x.TagId);
        builder.HasIndex(x => x.TagId);
    }
}

public sealed class PlaceImageConfiguration : IEntityTypeConfiguration<PlaceImage>
{
    public void Configure(EntityTypeBuilder<PlaceImage> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Url).HasMaxLength(500).IsRequired();
        builder.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId);
        builder.HasIndex(x => new { x.PlaceId, x.SortOrder });
    }
}

public sealed class SavedPlaceConfiguration : IEntityTypeConfiguration<SavedPlace>
{
    public void Configure(EntityTypeBuilder<SavedPlace> builder)
    {
        builder.HasKey(x => new { x.UserId, x.PlaceId });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId);
        builder.HasIndex(x => x.PlaceId);
    }
}

public sealed class ShopConfiguration : IEntityTypeConfiguration<Shop>
{
    public void Configure(EntityTypeBuilder<Shop> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.BusinessName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.LicenseNo).HasMaxLength(50).IsRequired();
        builder.Property(x => x.RejectReason).HasMaxLength(1000);

        builder.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerUserId);
        builder.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ApprovedBy);

        // BR-ACC-05, ERD (USERS ||--o| SHOPS): mỗi tài khoản Shop gắn với đúng một Shop.
        builder.HasIndex(x => x.OwnerUserId).IsUnique();

        // BR-PLC-04, BR-PLC-09: mỗi địa điểm tối đa một Shop chưa bị từ chối (tính cả pending).
        builder.HasIndex(x => x.PlaceId)
            .IsUnique()
            .HasFilter("status IN ('pending', 'approved')")
            .HasDatabaseName("ux_shops_place_id_holding");

        builder.HasIndex(x => x.Status);

        builder.ToTable(t =>
        {
            // BR-BKG-02: bật cọc thì phải có cách tính và mức tiền.
            t.HasCheckConstraint(
                "ck_shops_deposit_config",
                "NOT deposit_required OR (deposit_type IS NOT NULL AND deposit_amount IS NOT NULL)");
            t.HasCheckConstraint("ck_shops_deposit_amount", "deposit_amount IS NULL OR deposit_amount >= 0");
            // BR-PLC-12: từ chối Shop bắt buộc có lý do.
            t.HasCheckConstraint("ck_shops_reject_reason", "status <> 'rejected' OR reject_reason IS NOT NULL");
        });
    }
}
