using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng. Mỗi entity mới thêm một lớp IEntityTypeConfiguration ở đây hoặc file riêng cùng thư mục.

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(x => x.Id);

        // Đăng nhập bằng Cognito: tra users qua cognito_sub.
        builder.Property(x => x.CognitoSub).HasMaxLength(128).IsRequired();
        builder.HasIndex(x => x.CognitoSub).IsUnique();

        builder.Property(x => x.Email).HasMaxLength(254).IsRequired();
        builder.HasIndex(x => x.Email).IsUnique();

        // PostgreSQL cho phép nhiều NULL trong cột unique, nên số điện thoại tùy chọn vẫn unique được.
        builder.Property(x => x.Phone).HasMaxLength(20);
        builder.HasIndex(x => x.Phone).IsUnique();

        builder.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.AvatarUrl).HasMaxLength(500);
        builder.Property(x => x.Bio).HasMaxLength(1000);

        // gender_id tham chiếu bảng genders; thêm khi có entity Gender.
        builder.HasIndex(x => new { x.Role, x.Status });
    }
}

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

        builder.HasOne(x => x.Category)
            .WithMany()
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.Status, x.CategoryId });
    }
}
