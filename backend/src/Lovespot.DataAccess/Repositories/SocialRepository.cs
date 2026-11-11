using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>
/// Ai được thấy: bài và bình luận có tác giả mang một trong <see cref="AuthorStatuses"/>, không chặn nhau với
/// người xem (<see cref="ViewerId"/> null là Guest). Quy tắc chọn trạng thái do lớp Business truyền xuống.
/// </summary>
public sealed record SocialViewer(Guid? ViewerId, IReadOnlyCollection<UserStatus> AuthorStatuses);

/// <summary>Bộ lọc danh sách bài. Following: bài của người và Shop mà ViewerId follow, cùng bài của ViewerId.</summary>
public sealed record PostFilter(Guid? AuthorUserId = null, Guid? ShopId = null, Guid? PlaceId = null, bool Following = false);

public sealed record ReactionCount(Guid TargetId, int ReactionTypeId, int Count);

/// <summary>Một mục trong trang "được nhắc tới": nhắc tên kèm bài, và bình luận nếu nhắc trong bình luận.</summary>
public sealed record MentionSource(Mention Mention, Post Post, Comment? Comment);

/// <summary>Truy cập posts, post_images, reactions, reaction_types, comments, saved_posts, mentions.</summary>
public interface ISocialRepository
{
    // ---------- Bài ----------

    /// <summary>Bài nhìn thấy được (visible, chưa xóa, tác giả hợp lệ, không chặn nhau), mới nhất trước, sau con trỏ.</summary>
    Task<IReadOnlyList<Post>> ListPostsAsync(
        SocialViewer viewer, PostFilter filter, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct);

    /// <summary>Các bài nhìn thấy được trong danh sách id.</summary>
    Task<IReadOnlyList<Post>> GetVisiblePostsAsync(SocialViewer viewer, IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>Bài chưa xóa, có theo dõi thay đổi.</summary>
    Task<Post?> GetPostForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Bài kể cả đã xóa (thùng rác), có theo dõi thay đổi.</summary>
    Task<Post?> GetPostIncludingDeletedForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Bài đã xóa của người dùng, xóa sau <paramref name="deletedAfter"/>, xóa gần nhất trước.</summary>
    Task<IReadOnlyList<Post>> ListTrashAsync(
        Guid userId, DateTime deletedAfter, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct);

    void AddPost(Post post);

    Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetImagesAsync(IReadOnlyCollection<Guid> postIds, CancellationToken ct);

    /// <summary>Thay toàn bộ ảnh của bài theo thứ tự.</summary>
    Task ReplaceImagesAsync(Guid postId, IReadOnlyList<string> urls, DateTime now, CancellationToken ct);

    /// <summary>Số bình luận chưa xóa có tác giả mang trạng thái hợp lệ, theo bài.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountCommentsAsync(
        IReadOnlyCollection<Guid> postIds, IReadOnlyCollection<UserStatus> authorStatuses, CancellationToken ct);

    // ---------- Reaction ----------

    Task<IReadOnlyList<ReactionType>> GetReactionTypesAsync(bool activeOnly, CancellationToken ct);

    Task<ReactionType?> GetReactionTypeForUpdateAsync(int id, CancellationToken ct);

    void AddReactionType(ReactionType type);

    Task<IReadOnlyList<ReactionCount>> CountPostReactionsAsync(IReadOnlyCollection<Guid> postIds, CancellationToken ct);

    Task<IReadOnlyList<ReactionCount>> CountCommentReactionsAsync(IReadOnlyCollection<Guid> commentIds, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, int>> GetMyPostReactionsAsync(Guid userId, IReadOnlyCollection<Guid> postIds, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, int>> GetMyCommentReactionsAsync(Guid userId, IReadOnlyCollection<Guid> commentIds, CancellationToken ct);

    Task<Reaction?> GetPostReactionForUpdateAsync(Guid userId, Guid postId, CancellationToken ct);

    Task<Reaction?> GetCommentReactionForUpdateAsync(Guid userId, Guid commentId, CancellationToken ct);

    void AddReaction(Reaction reaction);

    void RemoveReaction(Reaction reaction);

    // ---------- Bình luận ----------

    /// <summary>
    /// Bình luận gốc của bài, cũ nhất trước, sau con trỏ. Gồm bình luận nhìn thấy được, và bình luận đã xóa nhưng còn
    /// trả lời nhìn thấy được (hiện dòng "Bình luận đã bị xóa").
    /// </summary>
    Task<IReadOnlyList<Comment>> ListTopCommentsAsync(
        SocialViewer viewer, Guid postId, DateTime? afterAt, Guid? afterId, int take, CancellationToken ct);

    /// <summary>Trả lời nhìn thấy được của một bình luận, cũ nhất trước, sau con trỏ.</summary>
    Task<IReadOnlyList<Comment>> ListRepliesAsync(
        SocialViewer viewer, Guid parentId, DateTime? afterAt, Guid? afterId, int take, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, int>> CountRepliesAsync(
        SocialViewer viewer, IReadOnlyCollection<Guid> parentIds, CancellationToken ct);

    /// <summary>Bình luận chưa xóa, nhìn thấy được với người xem.</summary>
    Task<Comment?> GetVisibleCommentAsync(SocialViewer viewer, Guid id, CancellationToken ct);

    /// <summary>Bình luận kể cả đã xóa, không theo dõi thay đổi.</summary>
    Task<Comment?> GetCommentIncludingDeletedAsync(Guid id, CancellationToken ct);

    /// <summary>Bình luận chưa xóa, có theo dõi thay đổi.</summary>
    Task<Comment?> GetCommentForUpdateAsync(Guid id, CancellationToken ct);

    void AddComment(Comment comment);

    // ---------- Lưu bài ----------

    Task<SavedPost?> GetSavedForUpdateAsync(Guid userId, Guid postId, CancellationToken ct);

    Task<HashSet<Guid>> GetSavedPostIdsAsync(Guid userId, IReadOnlyCollection<Guid> postIds, CancellationToken ct);

    /// <summary>Bài đã lưu còn nhìn thấy được, lưu gần nhất trước.</summary>
    Task<IReadOnlyList<Post>> ListSavedAsync(SocialViewer viewer, Guid userId, int skip, int take, CancellationToken ct);

    void AddSaved(SavedPost saved);

    void RemoveSaved(SavedPost saved);

    // ---------- Nhắc tên ----------

    /// <summary>Nhắc tên chưa bị gỡ của các bài hoặc bình luận.</summary>
    Task<IReadOnlyList<Mention>> GetActiveMentionsAsync(
        IReadOnlyCollection<Guid> postIds, IReadOnlyCollection<Guid> commentIds, CancellationToken ct);

    /// <summary>Mọi nhắc tên (kể cả đã tự gỡ) của một bài hoặc một bình luận, có theo dõi thay đổi.</summary>
    Task<IReadOnlyList<Mention>> GetMentionsOfSourceForUpdateAsync(Guid? postId, Guid? commentId, CancellationToken ct);

    Task<Mention?> GetMentionForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Trang "được nhắc tới" của một người dùng hoặc một Shop: nhắc tên chưa gỡ, bài và bình luận chưa xóa, bài không bị ẩn,
    /// tác giả nhìn thấy được (BR-SOC-08). Mới nhất trước, sau con trỏ.
    /// </summary>
    Task<IReadOnlyList<MentionSource>> ListMentionsOfAsync(
        SocialViewer viewer, Guid? userId, Guid? shopId, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct);

    void AddMention(Mention mention);

    void RemoveMention(Mention mention);
}

public sealed class SocialRepository(AppDbContext db) : ISocialRepository
{
    // ---------- Bài ----------

    public async Task<IReadOnlyList<Post>> ListPostsAsync(
        SocialViewer viewer, PostFilter filter, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = VisiblePosts(viewer);
        if (filter.AuthorUserId is { } author)
        {
            query = query.Where(p => p.UserId == author);
        }

        if (filter.ShopId is { } shop)
        {
            query = query.Where(p => p.ShopId == shop);
        }

        if (filter.PlaceId is { } place)
        {
            query = query.Where(p => p.PlaceId == place);
        }

        if (filter.Following && viewer.ViewerId is { } me)
        {
            query = query.Where(p => p.UserId == me
                || db.Follows.Any(f => f.FollowerId == me && f.FollowingUserId == p.UserId)
                || (p.ShopId != null && db.Follows.Any(f => f.FollowerId == me && f.FollowingShopId == p.ShopId)));
        }

        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(p => EF.Functions.LessThan(ValueTuple.Create(p.CreatedAt, p.Id), ValueTuple.Create(at, id)));
        }

        return await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(take).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Post>> GetVisiblePostsAsync(
        SocialViewer viewer, IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await VisiblePosts(viewer).Where(p => ids.Contains(p.Id)).ToListAsync(ct);

    public Task<Post?> GetPostForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Posts.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Post?> GetPostIncludingDeletedForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Posts.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Post>> ListTrashAsync(
        Guid userId, DateTime deletedAfter, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.Posts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.UserId == userId && p.DeletedAt != null && p.DeletedAt > deletedAfter);
        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(p => EF.Functions.LessThan(ValueTuple.Create(p.DeletedAt!.Value, p.Id), ValueTuple.Create(at, id)));
        }

        return await query.OrderByDescending(p => p.DeletedAt).ThenByDescending(p => p.Id).Take(take).ToListAsync(ct);
    }

    public void AddPost(Post post) => db.Posts.Add(post);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetImagesAsync(
        IReadOnlyCollection<Guid> postIds, CancellationToken ct)
    {
        var rows = await db.PostImages.AsNoTracking()
            .Where(i => postIds.Contains(i.PostId))
            .OrderBy(i => i.CreatedAt).ThenBy(i => i.Id)
            .ToListAsync(ct);
        return rows.GroupBy(i => i.PostId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(i => i.Url).ToList());
    }

    public async Task ReplaceImagesAsync(Guid postId, IReadOnlyList<string> urls, DateTime now, CancellationToken ct)
    {
        db.PostImages.RemoveRange(await db.PostImages.Where(i => i.PostId == postId).ToListAsync(ct));
        // post_images không có cột thứ tự: giữ thứ tự bằng created_at tăng dần.
        db.PostImages.AddRange(urls.Select((url, i) => new PostImage { PostId = postId, Url = url, CreatedAt = now.AddTicks(i * 10) }));
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountCommentsAsync(
        IReadOnlyCollection<Guid> postIds, IReadOnlyCollection<UserStatus> authorStatuses, CancellationToken ct) =>
        await db.Comments.AsNoTracking()
            .Where(c => postIds.Contains(c.PostId)
                && db.Users.Any(u => u.Id == c.UserId && authorStatuses.Contains(u.Status)))
            .GroupBy(c => c.PostId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    // ---------- Reaction ----------

    public async Task<IReadOnlyList<ReactionType>> GetReactionTypesAsync(bool activeOnly, CancellationToken ct) =>
        await db.ReactionTypes.AsNoTracking().Where(t => !activeOnly || t.IsActive).OrderBy(t => t.Id).ToListAsync(ct);

    public Task<ReactionType?> GetReactionTypeForUpdateAsync(int id, CancellationToken ct) =>
        db.ReactionTypes.FirstOrDefaultAsync(t => t.Id == id, ct);

    public void AddReactionType(ReactionType type) => db.ReactionTypes.Add(type);

    public async Task<IReadOnlyList<ReactionCount>> CountPostReactionsAsync(IReadOnlyCollection<Guid> postIds, CancellationToken ct) =>
        await db.Reactions.AsNoTracking()
            .Where(r => r.PostId != null && postIds.Contains(r.PostId.Value))
            .GroupBy(r => new { r.PostId, r.ReactionTypeId })
            .Select(g => new ReactionCount(g.Key.PostId!.Value, g.Key.ReactionTypeId, g.Count()))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ReactionCount>> CountCommentReactionsAsync(
        IReadOnlyCollection<Guid> commentIds, CancellationToken ct) =>
        await db.Reactions.AsNoTracking()
            .Where(r => r.CommentId != null && commentIds.Contains(r.CommentId.Value))
            .GroupBy(r => new { r.CommentId, r.ReactionTypeId })
            .Select(g => new ReactionCount(g.Key.CommentId!.Value, g.Key.ReactionTypeId, g.Count()))
            .ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, int>> GetMyPostReactionsAsync(
        Guid userId, IReadOnlyCollection<Guid> postIds, CancellationToken ct) =>
        await db.Reactions.AsNoTracking()
            .Where(r => r.UserId == userId && r.PostId != null && postIds.Contains(r.PostId.Value))
            .ToDictionaryAsync(r => r.PostId!.Value, r => r.ReactionTypeId, ct);

    public async Task<IReadOnlyDictionary<Guid, int>> GetMyCommentReactionsAsync(
        Guid userId, IReadOnlyCollection<Guid> commentIds, CancellationToken ct) =>
        await db.Reactions.AsNoTracking()
            .Where(r => r.UserId == userId && r.CommentId != null && commentIds.Contains(r.CommentId.Value))
            .ToDictionaryAsync(r => r.CommentId!.Value, r => r.ReactionTypeId, ct);

    public Task<Reaction?> GetPostReactionForUpdateAsync(Guid userId, Guid postId, CancellationToken ct) =>
        db.Reactions.FirstOrDefaultAsync(r => r.UserId == userId && r.PostId == postId, ct);

    public Task<Reaction?> GetCommentReactionForUpdateAsync(Guid userId, Guid commentId, CancellationToken ct) =>
        db.Reactions.FirstOrDefaultAsync(r => r.UserId == userId && r.CommentId == commentId, ct);

    public void AddReaction(Reaction reaction) => db.Reactions.Add(reaction);

    public void RemoveReaction(Reaction reaction) => db.Reactions.Remove(reaction);

    // ---------- Bình luận ----------

    public async Task<IReadOnlyList<Comment>> ListTopCommentsAsync(
        SocialViewer viewer, Guid postId, DateTime? afterAt, Guid? afterId, int take, CancellationToken ct)
    {
        var visible = VisibleComments(viewer);
        var query = db.Comments.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.PostId == postId && c.ParentCommentId == null)
            .Where(c => (c.DeletedAt == null && visible.Any(v => v.Id == c.Id))
                || (c.DeletedAt != null && visible.Any(r => r.ParentCommentId == c.Id)));
        if (afterAt is { } at && afterId is { } id)
        {
            query = query.Where(c => EF.Functions.GreaterThan(ValueTuple.Create(c.CreatedAt, c.Id), ValueTuple.Create(at, id)));
        }

        return await query.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Take(take).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Comment>> ListRepliesAsync(
        SocialViewer viewer, Guid parentId, DateTime? afterAt, Guid? afterId, int take, CancellationToken ct)
    {
        var query = VisibleComments(viewer).Where(c => c.ParentCommentId == parentId);
        if (afterAt is { } at && afterId is { } id)
        {
            query = query.Where(c => EF.Functions.GreaterThan(ValueTuple.Create(c.CreatedAt, c.Id), ValueTuple.Create(at, id)));
        }

        return await query.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Take(take).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountRepliesAsync(
        SocialViewer viewer, IReadOnlyCollection<Guid> parentIds, CancellationToken ct) =>
        await VisibleComments(viewer)
            .Where(c => c.ParentCommentId != null && parentIds.Contains(c.ParentCommentId.Value))
            .GroupBy(c => c.ParentCommentId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    public Task<Comment?> GetVisibleCommentAsync(SocialViewer viewer, Guid id, CancellationToken ct) =>
        VisibleComments(viewer).FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Comment?> GetCommentIncludingDeletedAsync(Guid id, CancellationToken ct) =>
        db.Comments.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Comment?> GetCommentForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Comments.FirstOrDefaultAsync(c => c.Id == id, ct);

    public void AddComment(Comment comment) => db.Comments.Add(comment);

    // ---------- Lưu bài ----------

    public Task<SavedPost?> GetSavedForUpdateAsync(Guid userId, Guid postId, CancellationToken ct) =>
        db.SavedPosts.FirstOrDefaultAsync(s => s.UserId == userId && s.PostId == postId, ct);

    public async Task<HashSet<Guid>> GetSavedPostIdsAsync(Guid userId, IReadOnlyCollection<Guid> postIds, CancellationToken ct) =>
        (await db.SavedPosts.AsNoTracking()
            .Where(s => s.UserId == userId && postIds.Contains(s.PostId))
            .Select(s => s.PostId)
            .ToListAsync(ct)).ToHashSet();

    public async Task<IReadOnlyList<Post>> ListSavedAsync(
        SocialViewer viewer, Guid userId, int skip, int take, CancellationToken ct) =>
        await db.SavedPosts.AsNoTracking()
            .Where(s => s.UserId == userId)
            .Join(VisiblePosts(viewer), s => s.PostId, p => p.Id, (s, p) => new { s, p })
            .OrderByDescending(x => x.s.CreatedAt).ThenBy(x => x.p.Id)
            .Skip(skip)
            .Take(take)
            .Select(x => x.p)
            .ToListAsync(ct);

    public void AddSaved(SavedPost saved) => db.SavedPosts.Add(saved);

    public void RemoveSaved(SavedPost saved) => db.SavedPosts.Remove(saved);

    // ---------- Nhắc tên ----------

    public async Task<IReadOnlyList<Mention>> GetActiveMentionsAsync(
        IReadOnlyCollection<Guid> postIds, IReadOnlyCollection<Guid> commentIds, CancellationToken ct) =>
        await db.Mentions.AsNoTracking()
            .Where(m => m.RemovedAt == null
                && ((m.PostId != null && postIds.Contains(m.PostId.Value))
                    || (m.CommentId != null && commentIds.Contains(m.CommentId.Value))))
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Mention>> GetMentionsOfSourceForUpdateAsync(
        Guid? postId, Guid? commentId, CancellationToken ct) =>
        await db.Mentions
            .Where(m => postId != null ? m.PostId == postId : m.CommentId == commentId)
            .ToListAsync(ct);

    public Task<Mention?> GetMentionForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Mentions.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<MentionSource>> ListMentionsOfAsync(
        SocialViewer viewer, Guid? userId, Guid? shopId, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var mentions = db.Mentions.AsNoTracking().Where(m => m.RemovedAt == null);
        mentions = shopId is { } sid
            ? mentions.Where(m => m.MentionedShopId == sid)
            : mentions.Where(m => m.MentionedUserId == userId);
        if (beforeAt is { } at && beforeId is { } id)
        {
            mentions = mentions.Where(m => EF.Functions.LessThan(ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(at, id)));
        }

        var posts = VisiblePosts(viewer);
        var comments = VisibleComments(viewer);
        var rows =
            from m in mentions
            join c in comments on m.CommentId equals (Guid?)c.Id into cs
            from c in cs.DefaultIfEmpty()
            join p in posts on (m.PostId ?? c.PostId) equals p.Id
            where m.CommentId == null || c != null
            orderby m.CreatedAt descending, m.Id descending
            select new MentionSource(m, p, c);
        return await rows.Take(take).ToListAsync(ct);
    }

    public void AddMention(Mention mention) => db.Mentions.Add(mention);

    public void RemoveMention(Mention mention) => db.Mentions.Remove(mention);

    // ---------- Lọc theo người xem ----------

    /// <summary>Bài chưa xóa, không bị ẩn, tác giả mang trạng thái hợp lệ, không chặn nhau với người xem.</summary>
    private IQueryable<Post> VisiblePosts(SocialViewer viewer)
    {
        var statuses = viewer.AuthorStatuses;
        var query = db.Posts.AsNoTracking()
            .Where(p => p.Status == PostStatus.Visible)
            .Where(p => db.Users.Any(u => u.Id == p.UserId && statuses.Contains(u.Status)));
        if (viewer.ViewerId is { } me)
        {
            query = query.Where(p => !db.Blocks.Any(b =>
                (b.BlockerId == me && b.BlockedId == p.UserId) || (b.BlockerId == p.UserId && b.BlockedId == me)));
        }

        return query;
    }

    /// <summary>Bình luận chưa xóa, tác giả mang trạng thái hợp lệ, không chặn nhau với người xem.</summary>
    private IQueryable<Comment> VisibleComments(SocialViewer viewer)
    {
        var statuses = viewer.AuthorStatuses;
        var query = db.Comments.AsNoTracking()
            .Where(c => db.Users.Any(u => u.Id == c.UserId && statuses.Contains(u.Status)));
        if (viewer.ViewerId is { } me)
        {
            query = query.Where(c => !db.Blocks.Any(b =>
                (b.BlockerId == me && b.BlockedId == c.UserId) || (b.BlockerId == c.UserId && b.BlockedId == me)));
        }

        return query;
    }
}
