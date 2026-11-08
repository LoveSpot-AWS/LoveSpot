using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Social;

/// <summary>Người đang xem hoặc đang viết, và quy tắc ai được thấy.</summary>
public sealed class SocialAccess(ICurrentUser currentUser, IShopRepository shops)
{
    /// <summary>
    /// BR-SOC-12: bài và bình luận của tài khoản bị khóa có thời hạn vẫn hiện; tự khóa (BR-ACC-07) hoặc bị ban thì ẩn.
    /// </summary>
    public static readonly UserStatus[] VisibleAuthorStatuses = [UserStatus.Active, UserStatus.Suspended];

    /// <summary>BR-MAT-11, BR-MAT-24: người xem đã đăng nhập không thấy bài, bình luận của người chặn nhau với mình.</summary>
    public SocialViewer Viewer => new(currentUser.UserId, VisibleAuthorStatuses);

    public Guid? UserId => currentUser.UserId;

    public string? Role => currentUser.Role;

    public Guid RequireMember()
    {
        if (currentUser.Role != Roles.Member)
        {
            throw new ForbiddenException("SOC_MEMBER_ONLY", "Chức năng chỉ dành cho Member.");
        }

        return currentUser.UserId!.Value;
    }

    /// <summary>
    /// Người viết bài, bình luận: Member, hoặc tài khoản Shop có Shop đã duyệt (viết dưới danh nghĩa quán, BR-PLC-06).
    /// </summary>
    public async Task<(Guid UserId, Shop? Shop)> RequireWriterAsync(CancellationToken ct)
    {
        var userId = currentUser.UserId!.Value;
        switch (currentUser.Role)
        {
            case Roles.Member:
                return (userId, null);
            case Roles.Shop:
                var shop = await shops.GetByOwnerAsync(userId, ct);
                if (shop is not { Status: ShopStatus.Approved })
                {
                    throw new ForbiddenException("SOC_SHOP_NOT_APPROVED", "Shop cần được duyệt trước khi đăng bài, bình luận.");
                }

                return (userId, shop);
            default:
                throw new ForbiddenException("SOC_ROLE_NOT_ALLOWED", "Chức năng chỉ dành cho Member và Shop.");
        }
    }

    public static (DateTime? At, Guid? Id) DecodeCursor(string? cursor)
    {
        if (cursor is null)
        {
            return (null, null);
        }

        return Cursor.TryDecode(cursor, out var at, out var id)
            ? (at, id)
            : throw new AppException("SOC_INVALID_CURSOR", "Con trỏ phân trang không hợp lệ.");
    }

    public static NotFoundException PostNotFound() => new("SOC_POST_NOT_FOUND", "Không tìm thấy bài viết.");

    public static NotFoundException CommentNotFound() => new("SOC_COMMENT_NOT_FOUND", "Không tìm thấy bình luận.");
}

/// <summary>Dựng DTO bài và bình luận theo lô: tác giả, ảnh, nhắc tên, reaction, số bình luận.</summary>
public sealed class SocialViewBuilder(
    ISocialRepository social,
    IUserRepository users,
    IShopRepository shops,
    IPlaceRepository places)
{
    public async Task<PostDto> BuildPostAsync(SocialViewer viewer, Post post, CancellationToken ct) =>
        (await BuildPostsAsync(viewer, [post], ct))[0];

    /// <summary>Giữ nguyên thứ tự <paramref name="posts"/>. Bài gốc của repost lấy theo quyền xem của người xem.</summary>
    public async Task<IReadOnlyList<PostDto>> BuildPostsAsync(SocialViewer viewer, IReadOnlyList<Post> posts, CancellationToken ct)
    {
        if (posts.Count == 0)
        {
            return [];
        }

        var originalIds = posts.Where(p => p.OriginalPostId is not null).Select(p => p.OriginalPostId!.Value).Distinct().ToList();
        var originals = originalIds.Count > 0
            ? (await social.GetVisiblePostsAsync(viewer, originalIds, ct)).ToDictionary(p => p.Id)
            : new Dictionary<Guid, Post>();

        var all = posts.Concat(originals.Values).DistinctBy(p => p.Id).ToList();
        var ids = all.Select(p => p.Id).ToList();

        var images = await social.GetImagesAsync(ids, ct);
        var mentions = await social.GetActiveMentionsAsync(ids, [], ct);
        var types = await ReactionTypesAsync(ct);
        var reactions = await social.CountPostReactionsAsync(ids, ct);
        var comments = await social.CountCommentsAsync(ids, SocialAccess.VisibleAuthorStatuses, ct);
        var mine = viewer.ViewerId is { } me ? await social.GetMyPostReactionsAsync(me, ids, ct) : new Dictionary<Guid, int>();
        var saved = viewer.ViewerId is { } me2 ? await social.GetSavedPostIdsAsync(me2, ids, ct) : [];
        var placeMap = (await places.GetManyAsync(all.Where(p => p.PlaceId is not null).Select(p => p.PlaceId!.Value).Distinct().ToList(), ct))
            .ToDictionary(p => p.Id);
        var people = await LoadPeopleAsync(
            all.Select(p => p.UserId).Concat(mentions.Where(m => m.MentionedUserId is not null).Select(m => m.MentionedUserId!.Value)),
            all.Where(p => p.ShopId is not null).Select(p => p.ShopId!.Value)
                .Concat(mentions.Where(m => m.MentionedShopId is not null).Select(m => m.MentionedShopId!.Value)),
            ct);

        PostDto Build(Post p, bool withOriginal)
        {
            PostDto? original = null;
            var unavailable = false;
            if (withOriginal && p.OriginalPostId is { } oid)
            {
                if (originals.TryGetValue(oid, out var o))
                {
                    original = Build(o, withOriginal: false);
                }
                else
                {
                    unavailable = true;
                }
            }

            return new PostDto(
                p.Id,
                Naming.ToSnakeCase(p.PostType.ToString()),
                p.ShopId is { } sid ? people.Shop(sid, p.UserId) : people.Author(p.UserId),
                p.PlaceId is { } pid && placeMap.TryGetValue(pid, out var place) ? new PostPlaceDto(place.Id, place.Name, place.Address) : null,
                p.Content,
                p.Rating,
                images.GetValueOrDefault(p.Id) ?? [],
                people.Mentions(mentions.Where(m => m.PostId == p.Id)),
                Counts(reactions, types, p.Id),
                comments.GetValueOrDefault(p.Id),
                mine.TryGetValue(p.Id, out var r) ? r : null,
                saved.Contains(p.Id),
                original,
                unavailable,
                p.CreatedAt,
                p.UpdatedAt);
        }

        return posts.Select(p => Build(p, withOriginal: true)).ToList();
    }

    /// <summary>Bình luận đã xóa (vẫn hiện vì còn trả lời) không có tác giả, nội dung, nhắc tên (BR-SOC-11).</summary>
    public async Task<IReadOnlyList<CommentDto>> BuildCommentsAsync(
        SocialViewer viewer, IReadOnlyList<Comment> comments, bool withReplyCounts, CancellationToken ct)
    {
        if (comments.Count == 0)
        {
            return [];
        }

        var ids = comments.Select(c => c.Id).ToList();
        var mentions = await social.GetActiveMentionsAsync([], ids, ct);
        var types = await ReactionTypesAsync(ct);
        var reactions = await social.CountCommentReactionsAsync(ids, ct);
        var mine = viewer.ViewerId is { } me ? await social.GetMyCommentReactionsAsync(me, ids, ct) : new Dictionary<Guid, int>();
        var replies = withReplyCounts ? await social.CountRepliesAsync(viewer, ids, ct) : new Dictionary<Guid, int>();
        var people = await LoadPeopleAsync(
            comments.Select(c => c.UserId).Concat(mentions.Where(m => m.MentionedUserId is not null).Select(m => m.MentionedUserId!.Value)),
            mentions.Where(m => m.MentionedShopId is not null).Select(m => m.MentionedShopId!.Value),
            ct);

        return comments.Select(c =>
        {
            var deleted = c.DeletedAt is not null;
            return new CommentDto(
                c.Id,
                c.PostId,
                c.ParentCommentId,
                deleted ? null : people.Author(c.UserId),
                deleted ? null : c.Content,
                deleted,
                deleted ? [] : people.Mentions(mentions.Where(m => m.CommentId == c.Id)),
                Counts(reactions, types, c.Id),
                mine.TryGetValue(c.Id, out var r) ? r : null,
                replies.GetValueOrDefault(c.Id),
                c.CreatedAt,
                c.UpdatedAt);
        }).ToList();
    }

    public async Task<IReadOnlyList<MentionItemDto>> BuildMentionItemsAsync(
        IReadOnlyList<MentionSource> rows, CancellationToken ct)
    {
        var people = await LoadPeopleAsync(
            rows.Select(r => r.Comment?.UserId ?? r.Post.UserId),
            rows.Where(r => r.Comment is null && r.Post.ShopId is not null).Select(r => r.Post.ShopId!.Value),
            ct);

        return rows.Select(r =>
        {
            var author = r.Comment is { } c
                ? people.Author(c.UserId)
                : r.Post.ShopId is { } sid ? people.Shop(sid, r.Post.UserId) : people.Author(r.Post.UserId);
            var text = r.Comment?.Content ?? r.Post.Content;
            return new MentionItemDto(
                r.Mention.Id,
                r.Comment is null ? "post" : "comment",
                r.Post.Id,
                r.Comment?.Id,
                author,
                text is null ? null : text.Length <= 200 ? text : text[..200],
                r.Mention.CreatedAt);
        }).ToList();
    }

    public async Task<IReadOnlyDictionary<int, ReactionType>> ReactionTypesAsync(CancellationToken ct) =>
        (await social.GetReactionTypesAsync(activeOnly: false, ct)).ToDictionary(t => t.Id);

    private static IReadOnlyList<ReactionCountDto> Counts(
        IReadOnlyList<ReactionCount> counts, IReadOnlyDictionary<int, ReactionType> types, Guid targetId) =>
        counts.Where(c => c.TargetId == targetId)
            .OrderBy(c => c.ReactionTypeId)
            .Select(c => new ReactionCountDto(c.ReactionTypeId, types.TryGetValue(c.ReactionTypeId, out var t) ? t.Code : "", c.Count))
            .ToList();

    /// <summary>Tài khoản và thẻ Shop cần để hiển thị tác giả, người và quán được nhắc.</summary>
    private async Task<People> LoadPeopleAsync(IEnumerable<Guid> userIds, IEnumerable<Guid> shopIds, CancellationToken ct)
    {
        var userList = userIds.Distinct().ToList();
        var userMap = (await users.GetManyAsync(userList, ct)).ToDictionary(u => u.Id);
        var shopOwners = userMap.Values.Where(u => u.Role == UserRole.Shop).Select(u => u.Id).ToList();
        var ownerShop = shopOwners.Count > 0 ? await shops.GetIdsByOwnersAsync(shopOwners, ct) : new Dictionary<Guid, Guid>();
        var allShops = shopIds.Concat(ownerShop.Values).Distinct().ToList();
        var cards = allShops.Count > 0 ? await shops.GetCardsAsync(allShops, ct) : new Dictionary<Guid, ShopCard>();
        return new People(userMap, ownerShop, cards);
    }

    private sealed record People(
        IReadOnlyDictionary<Guid, User> Users,
        IReadOnlyDictionary<Guid, Guid> OwnerShop,
        IReadOnlyDictionary<Guid, ShopCard> Cards)
    {
        /// <summary>Tài khoản Shop hiện dưới tên và ảnh của quán; người dùng hiện tên và ảnh đại diện.</summary>
        public AuthorDto Author(Guid userId)
        {
            if (OwnerShop.TryGetValue(userId, out var shopId) && Cards.ContainsKey(shopId))
            {
                return Shop(shopId, userId);
            }

            return Users.TryGetValue(userId, out var u)
                ? new AuthorDto("user", u.Id, u.Id, u.FullName, u.AvatarUrl)
                : new AuthorDto("user", userId, userId, string.Empty, null);
        }

        public AuthorDto Shop(Guid shopId, Guid ownerUserId) => Cards.TryGetValue(shopId, out var s)
            ? new AuthorDto("shop", s.ShopId, s.OwnerUserId, s.BusinessName, s.ImageUrl)
            : new AuthorDto("shop", shopId, ownerUserId, string.Empty, null);

        public IReadOnlyList<MentionDto> Mentions(IEnumerable<Mention> mentions) => mentions.Select(m =>
            m.MentionedShopId is { } sid
                ? new MentionDto(m.Id, "shop", sid, Cards.TryGetValue(sid, out var s) ? s.BusinessName : string.Empty)
                : new MentionDto(m.Id, "user", m.MentionedUserId!.Value,
                    Users.TryGetValue(m.MentionedUserId.Value, out var u) ? u.FullName : string.Empty))
            .ToList();
    }
}

/// <summary>
/// Ghi nhắc tên trong bài, bình luận. BR-SOC-05: chỉ nhắc Member đang active không chặn nhau với tác giả, và quán
/// đã có Shop (đã duyệt); người được nhắc nhận thông báo. BR-SOC-06: khi sửa, chỉ người mới được nhắc nhận thông báo.
/// BR-SOC-09: nhắc tên đã bị người được nhắc tự gỡ thì không thêm lại.
/// </summary>
public sealed class MentionWriter(
    ISocialRepository social,
    IUserRepository users,
    IShopRepository shops,
    IRelationshipRepository relationships,
    INotifier notifier,
    TimeProvider clock)
{
    private sealed record Target(Guid? UserId, Guid? ShopId, Guid NotifyUserId);

    /// <summary>Thay danh sách nhắc tên của bài hoặc bình luận bằng <paramref name="request"/>.</summary>
    public async Task SyncAsync(Guid authorId, Guid? postId, Guid? commentId, MentionsRequest request, CancellationToken ct)
    {
        var targets = await ValidateAsync(authorId, request, ct);
        var existing = await social.GetMentionsOfSourceForUpdateAsync(postId, commentId, ct);

        // Tác giả bỏ nhắc tên khi sửa: xóa dòng. Dòng người được nhắc đã tự gỡ thì giữ làm dấu (BR-SOC-09).
        foreach (var m in existing.Where(m => m.RemovedAt is null
                     && !targets.Any(t => t.UserId == m.MentionedUserId && t.ShopId == m.MentionedShopId)))
        {
            social.RemoveMention(m);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var t in targets.Where(t => !existing.Any(m => m.MentionedUserId == t.UserId && m.MentionedShopId == t.ShopId)))
        {
            var mention = new Mention
            {
                PostId = postId,
                CommentId = commentId,
                MentionedUserId = t.UserId,
                MentionedShopId = t.ShopId,
                CreatedAt = now,
            };
            social.AddMention(mention);
            await notifier.NotifyAsync(
                t.NotifyUserId, authorId, NotificationType.Mention,
                postId is not null ? NotificationTargetType.Post : NotificationTargetType.Comment,
                postId ?? commentId, ct);
        }
    }

    private async Task<IReadOnlyList<Target>> ValidateAsync(Guid authorId, MentionsRequest request, CancellationToken ct)
    {
        var userIds = request.UserIds ?? [];
        var shopIds = request.ShopIds ?? [];
        var targets = new List<Target>();

        if (userIds.Count > 0)
        {
            var found = (await users.GetManyAsync(userIds, ct)).ToDictionary(u => u.Id);
            var blocked = await relationships.GetBlockedEitherIdsAsync(authorId, ct);
            foreach (var id in userIds)
            {
                if (id == authorId
                    || !found.TryGetValue(id, out var u)
                    || u.Role != UserRole.Member
                    || u.Status != UserStatus.Active
                    || blocked.Contains(id))
                {
                    throw InvalidMention();
                }

                targets.Add(new Target(id, null, id));
            }
        }

        if (shopIds.Count > 0)
        {
            var cards = await shops.GetCardsAsync(shopIds, ct);
            var blocked = await relationships.GetBlockedEitherIdsAsync(authorId, ct);
            foreach (var id in shopIds)
            {
                if (!cards.TryGetValue(id, out var card)
                    || card.Status != ShopStatus.Approved
                    || card.OwnerStatus != UserStatus.Active
                    || card.OwnerUserId == authorId
                    || blocked.Contains(card.OwnerUserId))
                {
                    throw InvalidMention();
                }

                targets.Add(new Target(null, id, card.OwnerUserId));
            }
        }

        return targets;
    }

    private static AppException InvalidMention() =>
        new("SOC_INVALID_MENTION", "Chỉ nhắc được Member đang hoạt động và quán đã có Shop.");
}
