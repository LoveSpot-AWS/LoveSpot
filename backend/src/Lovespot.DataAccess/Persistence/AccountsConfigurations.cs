using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Accounts. Mỗi module có một file <Module>Configurations.cs trong thư mục này.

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

        builder.HasOne<Gender>().WithMany().HasForeignKey(x => x.GenderId);

        builder.HasIndex(x => new { x.Role, x.Status });

        // BR-ACC-15: Member bắt buộc có giới tính và ngày sinh; Shop, Staff, Admin để trống được.
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_users_member_profile",
            // BR-ACC-09: tài khoản đã xóa thì ngày sinh, giới tính được xóa cùng thông tin cá nhân.
            "role <> 'member' OR deleted_at IS NOT NULL OR (gender_id IS NOT NULL AND birth_date IS NOT NULL)"));
    }
}

public sealed class GenderConfiguration : IEntityTypeConfiguration<Gender>
{
    public void Configure(EntityTypeBuilder<Gender> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(50).IsRequired();
        builder.HasIndex(x => x.Name).IsUnique();
    }
}

public sealed class UserSeekingGenderConfiguration : IEntityTypeConfiguration<UserSeekingGender>
{
    public void Configure(EntityTypeBuilder<UserSeekingGender> builder)
    {
        builder.HasKey(x => new { x.UserId, x.GenderId });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Gender>().WithMany().HasForeignKey(x => x.GenderId);

        // Ghép đôi lọc hai chiều theo giới tính muốn tìm (BR-MAT-01).
        builder.HasIndex(x => new { x.GenderId, x.UserId });
    }
}

public sealed class UserInterestConfiguration : IEntityTypeConfiguration<UserInterest>
{
    public void Configure(EntityTypeBuilder<UserInterest> builder)
    {
        builder.HasKey(x => new { x.UserId, x.TagId });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Tag>().WithMany().HasForeignKey(x => x.TagId);
        builder.HasIndex(x => x.TagId);
    }
}

public sealed class ConsentConfiguration : IEntityTypeConfiguration<Consent>
{
    public void Configure(EntityTypeBuilder<Consent> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.PolicyVersion).HasMaxLength(50).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasIndex(x => x.UserId);
    }
}

public sealed class BannedIdentifierConfiguration : IEntityTypeConfiguration<BannedIdentifier>
{
    public void Configure(EntityTypeBuilder<BannedIdentifier> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ValueHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.ValueHash).IsUnique();
    }
}
