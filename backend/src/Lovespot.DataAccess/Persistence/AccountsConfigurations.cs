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

        // gender_id tham chiếu bảng genders; thêm khi có entity Gender.
        builder.HasIndex(x => new { x.Role, x.Status });
    }
}
