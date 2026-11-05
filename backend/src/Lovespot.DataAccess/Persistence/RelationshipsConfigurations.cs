using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lovespot.DataAccess.Persistence;

// Cấu hình bảng module Relationships. Ràng buộc theo cặp không phân biệt thứ tự (couples, connections)
// và trigger một Couple active mỗi người viết bằng SQL trong migration Relationships, vì EF không mô tả được.

public sealed class BlockConfiguration : IEntityTypeConfiguration<Block>
{
    public void Configure(EntityTypeBuilder<Block> builder)
    {
        builder.HasKey(x => new { x.BlockerId, x.BlockedId });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.BlockerId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.BlockedId);
        builder.HasIndex(x => x.BlockedId);
        builder.ToTable(t => t.HasCheckConstraint("ck_blocks_not_self", "blocker_id <> blocked_id"));
    }
}

public sealed class SwipeConfiguration : IEntityTypeConfiguration<Swipe>
{
    public void Configure(EntityTypeBuilder<Swipe> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.FromUserId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ToUserId);

        // BR-MAT-02: mỗi người chỉ quẹt một người một lần. Index này cũng dùng để tìm chiều ngược lại khi tạo match.
        builder.HasIndex(x => new { x.FromUserId, x.ToUserId }).IsUnique();
        builder.HasIndex(x => x.ToUserId);
        builder.ToTable(t => t.HasCheckConstraint("ck_swipes_not_self", "from_user_id <> to_user_id"));
    }
}

public sealed class MatchConfiguration : IEntityTypeConfiguration<Match>
{
    public void Configure(EntityTypeBuilder<Match> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.User1Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.User2Id);

        // BR-MAT-03 và Bàn giao (quyết định "Ghép đôi"): user1_id < user2_id, unique theo cặp,
        // nên hai người cùng bấm thích một lúc cũng chỉ tạo được một match.
        builder.HasIndex(x => new { x.User1Id, x.User2Id }).IsUnique();
        builder.HasIndex(x => x.User2Id);
        builder.ToTable(t => t.HasCheckConstraint("ck_matches_user_order", "user1_id < user2_id"));
    }
}

public sealed class CoupleConfiguration : IEntityTypeConfiguration<Couple>
{
    public void Configure(EntityTypeBuilder<Couple> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.User1Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.User2Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedBy);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.EndedBy);

        builder.HasIndex(x => new { x.User1Id, x.Status });
        builder.HasIndex(x => new { x.User2Id, x.Status });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_couples_not_self", "user1_id <> user2_id");
            t.HasCheckConstraint("ck_couples_requested_by", "requested_by IN (user1_id, user2_id)");
        });
    }
}

public sealed class ConnectionConfiguration : IEntityTypeConfiguration<Connection>
{
    public void Configure(EntityTypeBuilder<Connection> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RequesterId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.AddresseeId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.EndedBy);

        builder.HasIndex(x => new { x.RequesterId, x.Status });
        builder.HasIndex(x => new { x.AddresseeId, x.Status });
        builder.ToTable(t => t.HasCheckConstraint("ck_connections_not_self", "requester_id <> addressee_id"));
    }
}

public sealed class FollowConfiguration : IEntityTypeConfiguration<Follow>
{
    public void Configure(EntityTypeBuilder<Follow> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.FollowerId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.FollowingUserId);
        builder.HasOne<Shop>().WithMany().HasForeignKey(x => x.FollowingShopId);

        // Mỗi người follow một người hoặc một Shop tối đa một lần.
        builder.HasIndex(x => new { x.FollowerId, x.FollowingUserId })
            .IsUnique()
            .HasFilter("following_user_id IS NOT NULL");
        builder.HasIndex(x => new { x.FollowerId, x.FollowingShopId })
            .IsUnique()
            .HasFilter("following_shop_id IS NOT NULL");
        builder.HasIndex(x => x.FollowingUserId);
        builder.HasIndex(x => x.FollowingShopId);

        builder.ToTable(t =>
        {
            // BR-MAT-08: theo dõi đúng một đối tượng, người dùng hoặc trang Shop.
            t.HasCheckConstraint("ck_follows_one_target", "num_nonnulls(following_user_id, following_shop_id) = 1");
            t.HasCheckConstraint("ck_follows_not_self", "following_user_id IS NULL OR following_user_id <> follower_id");
        });
    }
}
