using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Một dòng quan hệ kèm tài khoản của người còn lại.</summary>
public sealed record WithUser<T>(T Item, User User);

/// <summary>Shop đang được follow, kèm địa điểm của Shop.</summary>
public sealed record FollowedShop(Follow Follow, Shop Shop, Place Place);

/// <summary>
/// Truy cập blocks, swipes, matches, couples, connections, follows. Chỉ đọc ghi; vai trò, trạng thái cần lọc
/// do lớp Business truyền xuống. Hàm "ForUpdate" trả dòng có theo dõi thay đổi để sửa.
/// </summary>
public interface IRelationshipRepository
{
    // ---------- Chặn ----------

    /// <summary>Một trong hai người đã chặn người kia.</summary>
    Task<bool> IsBlockedEitherAsync(Guid a, Guid b, CancellationToken ct);

    /// <summary>Id những người <paramref name="userId"/> đã chặn hoặc đã chặn <paramref name="userId"/>.</summary>
    Task<HashSet<Guid>> GetBlockedEitherIdsAsync(Guid userId, CancellationToken ct);

    Task<Block?> GetBlockForUpdateAsync(Guid blockerId, Guid blockedId, CancellationToken ct);

    /// <summary>Người <paramref name="blockerId"/> đã chặn, mới nhất trước.</summary>
    Task<IReadOnlyList<WithUser<Block>>> ListBlocksAsync(Guid blockerId, int skip, int take, CancellationToken ct);

    void AddBlock(Block block);

    void RemoveBlock(Block block);

    // ---------- Gợi ý, tìm kiếm ----------

    /// <summary>
    /// Ứng viên ghép đôi cho <paramref name="userId"/>: có vai trò, trạng thái cho trước; giới tính nằm trong danh sách
    /// người này muốn tìm và ngược lại; chưa bị người này quẹt; không chặn nhau. Xếp theo số sở thích chung
    /// giảm dần, rồi tài khoản mới trước.
    /// </summary>
    Task<IReadOnlyList<User>> GetSuggestionsAsync(
        Guid userId, int genderId, UserRole role, UserStatus status, int take, CancellationToken ct);

    /// <summary>Tìm theo họ tên (ILIKE <paramref name="pattern"/>), trừ chính mình và người chặn nhau với mình.</summary>
    Task<IReadOnlyList<User>> SearchUsersAsync(
        Guid viewerId, string pattern, UserRole role, UserStatus status, int skip, int take, CancellationToken ct);

    // ---------- Quẹt, match ----------

    Task<bool> SwipeExistsAsync(Guid fromUserId, Guid toUserId, CancellationToken ct);

    Task<bool> HasLikedAsync(Guid fromUserId, Guid toUserId, CancellationToken ct);

    void AddSwipe(Swipe swipe);

    /// <summary>Match của cặp, không phân biệt thứ tự hai người.</summary>
    Task<Match?> GetMatchForPairForUpdateAsync(Guid a, Guid b, CancellationToken ct);

    Task<Match?> GetMatchForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Match có trạng thái cho trước của người dùng, người còn lại có trạng thái <paramref name="otherStatus"/>.</summary>
    Task<IReadOnlyList<WithUser<Match>>> ListMatchesAsync(
        Guid userId, MatchStatus status, UserStatus otherStatus, int skip, int take, CancellationToken ct);

    void AddMatch(Match match);

    /// <summary>Trong <paramref name="among"/>, những người đang có match active với <paramref name="userId"/>.</summary>
    Task<HashSet<Guid>> GetActiveMatchPartnerIdsAsync(Guid userId, IReadOnlyCollection<Guid> among, CancellationToken ct);

    // ---------- Couple ----------

    Task<Couple?> GetCoupleForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Không theo dõi thay đổi: đọc trước để biết hai người, rồi đọc lại bằng hàm ForUpdate trong khóa.</summary>
    Task<Couple?> GetCoupleAsync(Guid id, CancellationToken ct);

    /// <summary>Couple có trạng thái cho trước mà người dùng là một bên, có theo dõi thay đổi.</summary>
    Task<Couple?> GetCoupleOfUserForUpdateAsync(Guid userId, CoupleStatus status, CancellationToken ct);

    /// <summary>Có người nào trong danh sách đang ở trong Couple có trạng thái cho trước.</summary>
    Task<bool> AnyCoupleOfUsersAsync(IReadOnlyCollection<Guid> userIds, CoupleStatus status, CancellationToken ct);

    /// <summary>Các dòng couples giữa hai người với trạng thái trong danh sách, có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Couple>> GetCouplesBetweenForUpdateAsync(
        Guid a, Guid b, IReadOnlyCollection<CoupleStatus> statuses, CancellationToken ct);

    /// <summary>Hai người từng có dòng couples với trạng thái cho trước.</summary>
    Task<bool> AnyCoupleBetweenAsync(Guid a, Guid b, CoupleStatus status, CancellationToken ct);

    /// <summary>Dòng couples có trạng thái cho trước mà một trong các người dùng là một bên, có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Couple>> GetCouplesOfUsersForUpdateAsync(
        IReadOnlyCollection<Guid> userIds, CoupleStatus status, CancellationToken ct);

    /// <summary>Couple có trạng thái cho trước của các người dùng, không theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Couple>> GetCouplesOfUsersAsync(
        IReadOnlyCollection<Guid> userIds, CoupleStatus status, CancellationToken ct);

    void AddCouple(Couple couple);

    // ---------- Kết nối ----------

    Task<Connection?> GetConnectionForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Không theo dõi thay đổi: đọc trước để biết hai người, rồi đọc lại bằng hàm ForUpdate trong khóa.</summary>
    Task<Connection?> GetConnectionAsync(Guid id, CancellationToken ct);

    /// <summary>Các dòng connections giữa hai người với trạng thái trong danh sách, có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Connection>> GetConnectionsBetweenForUpdateAsync(
        Guid a, Guid b, IReadOnlyCollection<ConnectionStatus> statuses, CancellationToken ct);

    /// <summary>
    /// Kết nối của người dùng theo trạng thái. <paramref name="outgoing"/>: true là lời mời mình gửi, false là
    /// lời mời mình nhận, null là cả hai chiều. Người còn lại có trạng thái <paramref name="otherStatus"/>.
    /// </summary>
    Task<IReadOnlyList<WithUser<Connection>>> ListConnectionsAsync(
        Guid userId, ConnectionStatus status, bool? outgoing, UserStatus otherStatus, int skip, int take, CancellationToken ct);

    void AddConnection(Connection connection);

    /// <summary>Trong <paramref name="among"/>, những người đã kết nối (accepted) với <paramref name="userId"/>.</summary>
    Task<HashSet<Guid>> GetConnectedIdsAsync(Guid userId, IReadOnlyCollection<Guid> among, CancellationToken ct);

    // ---------- Follow ----------

    Task<Follow?> GetUserFollowForUpdateAsync(Guid followerId, Guid followingUserId, CancellationToken ct);

    Task<Follow?> GetShopFollowForUpdateAsync(Guid followerId, Guid shopId, CancellationToken ct);

    /// <summary>
    /// Follow giữa hai tài khoản theo cả hai chiều: follow người dùng, và follow trang Shop do người kia sở hữu.
    /// </summary>
    Task<IReadOnlyList<Follow>> GetFollowsBetweenForUpdateAsync(Guid a, Guid b, CancellationToken ct);

    Task<IReadOnlyList<WithUser<Follow>>> ListFollowedUsersAsync(
        Guid followerId, UserStatus status, int skip, int take, CancellationToken ct);

    Task<IReadOnlyList<FollowedShop>> ListFollowedShopsAsync(Guid followerId, int skip, int take, CancellationToken ct);

    /// <summary>Người follow một người dùng (khi <paramref name="shopId"/> null) hoặc một trang Shop.</summary>
    Task<IReadOnlyList<WithUser<Follow>>> ListFollowersAsync(
        Guid? userId, Guid? shopId, UserStatus status, int skip, int take, CancellationToken ct);

    void AddFollow(Follow follow);

    void RemoveFollow(Follow follow);
}

public sealed class RelationshipRepository(AppDbContext db) : IRelationshipRepository
{
    // ---------- Chặn ----------

    public Task<bool> IsBlockedEitherAsync(Guid a, Guid b, CancellationToken ct) =>
        db.Blocks.AnyAsync(x => (x.BlockerId == a && x.BlockedId == b) || (x.BlockerId == b && x.BlockedId == a), ct);

    public async Task<HashSet<Guid>> GetBlockedEitherIdsAsync(Guid userId, CancellationToken ct)
    {
        var ids = await db.Blocks.AsNoTracking()
            .Where(x => x.BlockerId == userId || x.BlockedId == userId)
            .Select(x => x.BlockerId == userId ? x.BlockedId : x.BlockerId)
            .ToListAsync(ct);
        return ids.ToHashSet();
    }

    public Task<Block?> GetBlockForUpdateAsync(Guid blockerId, Guid blockedId, CancellationToken ct) =>
        db.Blocks.FirstOrDefaultAsync(x => x.BlockerId == blockerId && x.BlockedId == blockedId, ct);

    public async Task<IReadOnlyList<WithUser<Block>>> ListBlocksAsync(Guid blockerId, int skip, int take, CancellationToken ct) =>
        await db.Blocks.AsNoTracking()
            .Where(x => x.BlockerId == blockerId)
            .Join(db.Users, x => x.BlockedId, u => u.Id, (x, u) => new { x, u })
            .OrderByDescending(r => r.x.CreatedAt)
            .ThenBy(r => r.x.BlockedId)
            .Skip(skip)
            .Take(take)
            .Select(r => new WithUser<Block>(r.x, r.u))
            .ToListAsync(ct);

    public void AddBlock(Block block) => db.Blocks.Add(block);

    public void RemoveBlock(Block block) => db.Blocks.Remove(block);

    // ---------- Gợi ý, tìm kiếm ----------

    public async Task<IReadOnlyList<User>> GetSuggestionsAsync(
        Guid userId, int genderId, UserRole role, UserStatus status, int take, CancellationToken ct)
    {
        var seeking = db.UserSeekingGenders.Where(s => s.UserId == userId).Select(s => s.GenderId);
        var myInterests = db.UserInterests.Where(i => i.UserId == userId).Select(i => i.TagId);

        return await db.Users.AsNoTracking()
            .Where(u => u.Id != userId && u.Role == role && u.Status == status)
            .Where(u => u.GenderId != null && seeking.Contains(u.GenderId.Value))
            .Where(u => db.UserSeekingGenders.Any(s => s.UserId == u.Id && s.GenderId == genderId))
            .Where(u => !db.Swipes.Any(s => s.FromUserId == userId && s.ToUserId == u.Id))
            .Where(u => !db.Blocks.Any(b =>
                (b.BlockerId == userId && b.BlockedId == u.Id) || (b.BlockerId == u.Id && b.BlockedId == userId)))
            .OrderByDescending(u => db.UserInterests.Count(i => i.UserId == u.Id && myInterests.Contains(i.TagId)))
            .ThenByDescending(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .Take(take)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<User>> SearchUsersAsync(
        Guid viewerId, string pattern, UserRole role, UserStatus status, int skip, int take, CancellationToken ct) =>
        await db.Users.AsNoTracking()
            .Where(u => u.Id != viewerId && u.Role == role && u.Status == status)
            .Where(u => EF.Functions.ILike(u.FullName, pattern, "\\"))
            .Where(u => !db.Blocks.Any(b =>
                (b.BlockerId == viewerId && b.BlockedId == u.Id) || (b.BlockerId == u.Id && b.BlockedId == viewerId)))
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    // ---------- Quẹt, match ----------

    public Task<bool> SwipeExistsAsync(Guid fromUserId, Guid toUserId, CancellationToken ct) =>
        db.Swipes.AnyAsync(s => s.FromUserId == fromUserId && s.ToUserId == toUserId, ct);

    public Task<bool> HasLikedAsync(Guid fromUserId, Guid toUserId, CancellationToken ct) =>
        db.Swipes.AnyAsync(s => s.FromUserId == fromUserId && s.ToUserId == toUserId && s.Action == SwipeAction.Like, ct);

    public void AddSwipe(Swipe swipe) => db.Swipes.Add(swipe);

    public Task<Match?> GetMatchForPairForUpdateAsync(Guid a, Guid b, CancellationToken ct)
    {
        var (user1, user2) = a.CompareTo(b) < 0 ? (a, b) : (b, a);
        return db.Matches.FirstOrDefaultAsync(m => m.User1Id == user1 && m.User2Id == user2, ct);
    }

    public Task<Match?> GetMatchForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Matches.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<WithUser<Match>>> ListMatchesAsync(
        Guid userId, MatchStatus status, UserStatus otherStatus, int skip, int take, CancellationToken ct) =>
        await db.Matches.AsNoTracking()
            .Where(m => m.Status == status && (m.User1Id == userId || m.User2Id == userId))
            .Join(db.Users.Where(u => u.Status == otherStatus),
                m => m.User1Id == userId ? m.User2Id : m.User1Id, u => u.Id, (m, u) => new { m, u })
            .OrderByDescending(r => r.m.CreatedAt)
            .ThenBy(r => r.m.Id)
            .Skip(skip)
            .Take(take)
            .Select(r => new WithUser<Match>(r.m, r.u))
            .ToListAsync(ct);

    public void AddMatch(Match match) => db.Matches.Add(match);

    public async Task<HashSet<Guid>> GetActiveMatchPartnerIdsAsync(
        Guid userId, IReadOnlyCollection<Guid> among, CancellationToken ct) =>
        (await db.Matches.AsNoTracking()
            .Where(m => m.Status == MatchStatus.Active && (m.User1Id == userId || m.User2Id == userId))
            .Select(m => m.User1Id == userId ? m.User2Id : m.User1Id)
            .Where(id => among.Contains(id))
            .ToListAsync(ct)).ToHashSet();

    // ---------- Couple ----------

    public Task<Couple?> GetCoupleForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Couples.FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Couple?> GetCoupleAsync(Guid id, CancellationToken ct) =>
        db.Couples.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Couple?> GetCoupleOfUserForUpdateAsync(Guid userId, CoupleStatus status, CancellationToken ct) =>
        db.Couples.FirstOrDefaultAsync(c => c.Status == status && (c.User1Id == userId || c.User2Id == userId), ct);

    public Task<bool> AnyCoupleOfUsersAsync(IReadOnlyCollection<Guid> userIds, CoupleStatus status, CancellationToken ct) =>
        db.Couples.AnyAsync(c => c.Status == status && (userIds.Contains(c.User1Id) || userIds.Contains(c.User2Id)), ct);

    public async Task<IReadOnlyList<Couple>> GetCouplesBetweenForUpdateAsync(
        Guid a, Guid b, IReadOnlyCollection<CoupleStatus> statuses, CancellationToken ct) =>
        await db.Couples
            .Where(c => statuses.Contains(c.Status)
                && ((c.User1Id == a && c.User2Id == b) || (c.User1Id == b && c.User2Id == a)))
            .ToListAsync(ct);

    public Task<bool> AnyCoupleBetweenAsync(Guid a, Guid b, CoupleStatus status, CancellationToken ct) =>
        db.Couples.AnyAsync(c => c.Status == status
            && ((c.User1Id == a && c.User2Id == b) || (c.User1Id == b && c.User2Id == a)), ct);

    public async Task<IReadOnlyList<Couple>> GetCouplesOfUsersForUpdateAsync(
        IReadOnlyCollection<Guid> userIds, CoupleStatus status, CancellationToken ct) =>
        await db.Couples
            .Where(c => c.Status == status && (userIds.Contains(c.User1Id) || userIds.Contains(c.User2Id)))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Couple>> GetCouplesOfUsersAsync(
        IReadOnlyCollection<Guid> userIds, CoupleStatus status, CancellationToken ct) =>
        await db.Couples.AsNoTracking()
            .Where(c => c.Status == status && (userIds.Contains(c.User1Id) || userIds.Contains(c.User2Id)))
            .ToListAsync(ct);

    public void AddCouple(Couple couple) => db.Couples.Add(couple);

    // ---------- Kết nối ----------

    public Task<Connection?> GetConnectionForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Connections.FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Connection?> GetConnectionAsync(Guid id, CancellationToken ct) =>
        db.Connections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<Connection>> GetConnectionsBetweenForUpdateAsync(
        Guid a, Guid b, IReadOnlyCollection<ConnectionStatus> statuses, CancellationToken ct) =>
        await db.Connections
            .Where(c => statuses.Contains(c.Status)
                && ((c.RequesterId == a && c.AddresseeId == b) || (c.RequesterId == b && c.AddresseeId == a)))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<WithUser<Connection>>> ListConnectionsAsync(
        Guid userId, ConnectionStatus status, bool? outgoing, UserStatus otherStatus, int skip, int take, CancellationToken ct)
    {
        var query = db.Connections.AsNoTracking().Where(c => c.Status == status);
        query = outgoing switch
        {
            true => query.Where(c => c.RequesterId == userId),
            false => query.Where(c => c.AddresseeId == userId),
            null => query.Where(c => c.RequesterId == userId || c.AddresseeId == userId),
        };

        return await query
            .Join(db.Users.Where(u => u.Status == otherStatus),
                c => c.RequesterId == userId ? c.AddresseeId : c.RequesterId, u => u.Id, (c, u) => new { c, u })
            .OrderByDescending(r => r.c.RespondedAt ?? r.c.CreatedAt)
            .ThenBy(r => r.c.Id)
            .Skip(skip)
            .Take(take)
            .Select(r => new WithUser<Connection>(r.c, r.u))
            .ToListAsync(ct);
    }

    public void AddConnection(Connection connection) => db.Connections.Add(connection);

    public async Task<HashSet<Guid>> GetConnectedIdsAsync(
        Guid userId, IReadOnlyCollection<Guid> among, CancellationToken ct) =>
        (await db.Connections.AsNoTracking()
            .Where(c => c.Status == ConnectionStatus.Accepted && (c.RequesterId == userId || c.AddresseeId == userId))
            .Select(c => c.RequesterId == userId ? c.AddresseeId : c.RequesterId)
            .Where(id => among.Contains(id))
            .ToListAsync(ct)).ToHashSet();

    // ---------- Follow ----------

    public Task<Follow?> GetUserFollowForUpdateAsync(Guid followerId, Guid followingUserId, CancellationToken ct) =>
        db.Follows.FirstOrDefaultAsync(f => f.FollowerId == followerId && f.FollowingUserId == followingUserId, ct);

    public Task<Follow?> GetShopFollowForUpdateAsync(Guid followerId, Guid shopId, CancellationToken ct) =>
        db.Follows.FirstOrDefaultAsync(f => f.FollowerId == followerId && f.FollowingShopId == shopId, ct);

    public async Task<IReadOnlyList<Follow>> GetFollowsBetweenForUpdateAsync(Guid a, Guid b, CancellationToken ct)
    {
        var shopsOfA = db.Shops.Where(s => s.OwnerUserId == a).Select(s => (Guid?)s.Id);
        var shopsOfB = db.Shops.Where(s => s.OwnerUserId == b).Select(s => (Guid?)s.Id);

        return await db.Follows
            .Where(f =>
                (f.FollowerId == a && (f.FollowingUserId == b || shopsOfB.Contains(f.FollowingShopId)))
                || (f.FollowerId == b && (f.FollowingUserId == a || shopsOfA.Contains(f.FollowingShopId))))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WithUser<Follow>>> ListFollowedUsersAsync(
        Guid followerId, UserStatus status, int skip, int take, CancellationToken ct) =>
        await db.Follows.AsNoTracking()
            .Where(f => f.FollowerId == followerId && f.FollowingUserId != null)
            .Join(db.Users.Where(u => u.Status == status), f => f.FollowingUserId, u => u.Id, (f, u) => new { f, u })
            .OrderByDescending(r => r.f.CreatedAt)
            .ThenBy(r => r.f.Id)
            .Skip(skip)
            .Take(take)
            .Select(r => new WithUser<Follow>(r.f, r.u))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<FollowedShop>> ListFollowedShopsAsync(
        Guid followerId, int skip, int take, CancellationToken ct) =>
        await db.Follows.AsNoTracking()
            .Where(f => f.FollowerId == followerId && f.FollowingShopId != null)
            .Join(db.Shops, f => f.FollowingShopId, s => s.Id, (f, s) => new { f, s })
            .Join(db.Places.IgnoreQueryFilters(), r => r.s.PlaceId, p => p.Id, (r, p) => new { r.f, r.s, p })
            .OrderByDescending(r => r.f.CreatedAt)
            .ThenBy(r => r.f.Id)
            .Skip(skip)
            .Take(take)
            .Select(r => new FollowedShop(r.f, r.s, r.p))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<WithUser<Follow>>> ListFollowersAsync(
        Guid? userId, Guid? shopId, UserStatus status, int skip, int take, CancellationToken ct)
    {
        var query = db.Follows.AsNoTracking();
        query = shopId is { } sid
            ? query.Where(f => f.FollowingShopId == sid)
            : query.Where(f => f.FollowingUserId == userId);

        return await query
            .Join(db.Users.Where(u => u.Status == status), f => f.FollowerId, u => u.Id, (f, u) => new { f, u })
            .OrderByDescending(r => r.f.CreatedAt)
            .ThenBy(r => r.f.Id)
            .Skip(skip)
            .Take(take)
            .Select(r => new WithUser<Follow>(r.f, r.u))
            .ToListAsync(ct);
    }

    public void AddFollow(Follow follow) => db.Follows.Add(follow);

    public void RemoveFollow(Follow follow) => db.Follows.Remove(follow);
}
