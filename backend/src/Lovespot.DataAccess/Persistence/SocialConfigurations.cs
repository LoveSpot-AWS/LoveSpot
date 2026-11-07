using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Social.

public sealed class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId);
        builder.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId);
        builder.HasOne<Post>().WithMany().HasForeignKey(x => x.OriginalPostId);

        // Bảng tin, bài của một người, trang Shop, bài về một địa điểm (UC-SOC-01): mới nhất trước.
        builder.HasIndex(x => new { x.CreatedAt, x.Id });
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
        builder.HasIndex(x => new { x.ShopId, x.CreatedAt });
        builder.HasIndex(x => new { x.PlaceId, x.CreatedAt });
        builder.HasIndex(x => x.OriginalPostId);

        builder.ToTable(t =>
        {
            // BR-SOC-02: chỉ bài review của người dùng (không phải Shop) có chấm sao, số nguyên từ 1 đến 5.
            t.HasCheckConstraint("ck_posts_rating", "rating IS NULL OR (post_type = 'review' AND shop_id IS NULL AND rating BETWEEN 1 AND 5)");
            // BR-PLC-06: bài giới thiệu quán đăng dưới danh nghĩa Shop.
            t.HasCheckConstraint("ck_posts_shop_intro", "post_type <> 'shop_intro' OR shop_id IS NOT NULL");
            // BR-SOC-04: repost trỏ tới bài gốc, và chỉ repost mới có bài gốc.
            t.HasCheckConstraint("ck_posts_repost", "(post_type = 'repost') = (original_post_id IS NOT NULL)");
        });
    }
}

public sealed class PostImageConfiguration : IEntityTypeConfiguration<PostImage>
{
    public void Configure(EntityTypeBuilder<PostImage> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Url).HasMaxLength(500).IsRequired();
        builder.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId);
        builder.HasIndex(x => x.PostId);
    }
}

public sealed class ReactionTypeConfiguration : IEntityTypeConfiguration<ReactionType>
{
    public void Configure(EntityTypeBuilder<ReactionType> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(50).IsRequired();
        builder.Property(x => x.IconUrl).HasMaxLength(500);
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class ReactionConfiguration : IEntityTypeConfiguration<Reaction>
{
    public void Configure(EntityTypeBuilder<Reaction> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId);
        builder.HasOne<Comment>().WithMany().HasForeignKey(x => x.CommentId);
        builder.HasOne<ReactionType>().WithMany().HasForeignKey(x => x.ReactionTypeId);

        // BR-SOC-03: mỗi người một reaction trên mỗi bài, mỗi bình luận.
        builder.HasIndex(x => new { x.UserId, x.PostId }).IsUnique().HasFilter("post_id IS NOT NULL");
        builder.HasIndex(x => new { x.UserId, x.CommentId }).IsUnique().HasFilter("comment_id IS NOT NULL");
        builder.HasIndex(x => x.PostId);
        builder.HasIndex(x => x.CommentId);

        builder.ToTable(t => t.HasCheckConstraint("ck_reactions_one_target", "num_nonnulls(post_id, comment_id) = 1"));
    }
}

public sealed class CommentConfiguration : IEntityTypeConfiguration<Comment>
{
    public void Configure(EntityTypeBuilder<Comment> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Content).IsRequired();
        builder.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Comment>().WithMany().HasForeignKey(x => x.ParentCommentId);

        builder.HasIndex(x => new { x.PostId, x.CreatedAt });
        builder.HasIndex(x => x.ParentCommentId);
        builder.HasIndex(x => x.UserId);
    }
}

public sealed class SavedPostConfiguration : IEntityTypeConfiguration<SavedPost>
{
    public void Configure(EntityTypeBuilder<SavedPost> builder)
    {
        builder.HasKey(x => new { x.UserId, x.PostId });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId);
        builder.HasIndex(x => x.PostId);
    }
}

public sealed class MentionConfiguration : IEntityTypeConfiguration<Mention>
{
    public void Configure(EntityTypeBuilder<Mention> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId);
        builder.HasOne<Comment>().WithMany().HasForeignKey(x => x.CommentId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.MentionedUserId);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.MentionedShopId);

        builder.HasIndex(x => x.PostId);
        builder.HasIndex(x => x.CommentId);

        // Trang "được nhắc tới" của người dùng hoặc Shop, mới nhất trước.
        builder.HasIndex(x => new { x.MentionedUserId, x.CreatedAt });
        builder.HasIndex(x => new { x.MentionedShopId, x.CreatedAt });

        builder.ToTable(t =>
        {
            // Nhắc tên nằm trong đúng một bài hoặc một bình luận, và nhắc đúng một người hoặc một quán (BR-SOC-05).
            t.HasCheckConstraint("ck_mentions_one_source", "num_nonnulls(post_id, comment_id) = 1");
            t.HasCheckConstraint("ck_mentions_one_target", "num_nonnulls(mentioned_user_id, mentioned_shop_id) = 1");
        });
    }
}
