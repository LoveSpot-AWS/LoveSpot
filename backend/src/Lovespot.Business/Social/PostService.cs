using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Social;

public interface IPostService
{
    Task<IReadOnlyList<ReactionTypeDto>> GetReactionTypesAsync(CancellationToken ct);
    Task<CursorPage<PostDto>> FeedAsync(FeedQuery query, CancellationToken ct);
    Task<PostDto> GetAsync(Guid id, CancellationToken ct);
    Task<CursorPage<PostDto>> ListByUserAsync(Guid userId, CursorQuery query, CancellationToken ct);
    Task<CursorPage<PostDto>> ListByShopAsync(Guid shopId, CursorQuery query, CancellationToken ct);
    Task<CursorPage<PostDto>> ListByPlaceAsync(Guid placeId, CursorQuery query, CancellationToken ct);
    Task<PostDto> CreateAsync(CreatePostRequest request, CancellationToken ct);
    Task<PostDto> UpdateAsync(Guid id, UpdatePostRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task<CursorPage<TrashPostDto>> ListTrashAsync(CursorQuery query, CancellationToken ct);
    Task<PostDto> RestoreAsync(Guid id, CancellationToken ct);
    Task SaveAsync(Guid postId, CancellationToken ct);
    Task UnsaveAsync(Guid postId, CancellationToken ct);
    Task<PageResult<PostDto>> ListSavedAsync(PageQuery page, CancellationToken ct);
}

/// <summary>UC-SOC-01..05, UC-SOC-08, UC-SOC-09: xem, đăng, sửa, xóa, khôi phục, repost, lưu bài.</summary>
public sealed class PostService(
    SocialAccess access,
    SocialViewBuilder views,
    MentionWriter mentionWriter,
    ISocialRepository social,
    IPlaceRepository places,
    ISystemSettings settings,
    INotifier notifier,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<CreatePostRequest> createValidator,
    IValidator<UpdatePostRequest> updateValidator,
    IValidator<FeedQuery> feedValidator,
    IValidator<CursorQuery> cursorValidator,
    IValidator<PageQuery> pageValidator) : IPostService
{
    public const string TrashRetentionDaysKey = "social.trash_retention_days";

    public async Task<IReadOnlyList<ReactionTypeDto>> GetReactionTypesAsync(CancellationToken ct) =>
        (await social.GetReactionTypesAsync(activeOnly: true, ct))
        .Select(t => new ReactionTypeDto(t.Id, t.Code, t.Name, t.IconUrl))
        .ToList();

    // ---------- Xem bài (Guest xem được, UC-SOC-01) ----------

    /// <summary>
    /// BR-SOC-10: "all" là mọi bài, mới nhất trước (mặc định, Guest chỉ có tab này); "following" là bài của người và Shop
    /// mình follow cùng bài của mình. Không hiện bài bị ẩn, đã xóa, của người chặn nhau, của tài khoản tự khóa hoặc bị ban.
    /// </summary>
    public async Task<CursorPage<PostDto>> FeedAsync(FeedQuery query, CancellationToken ct)
    {
        await feedValidator.ValidateAndThrowAsync(query, ct);
        var following = query.Scope == "following";
        if (following && access.UserId is null)
        {
            throw new AppException("SOC_SIGN_IN_REQUIRED", "Đăng nhập để xem bài của người bạn theo dõi.", 401);
        }

        return await PageAsync(new PostFilter(Following: following), query.Cursor, query.Limit, ct);
    }

    public async Task<PostDto> GetAsync(Guid id, CancellationToken ct)
    {
        var post = (await social.GetVisiblePostsAsync(access.Viewer, [id], ct)).FirstOrDefault()
            ?? throw SocialAccess.PostNotFound();
        return await views.BuildPostAsync(access.Viewer, post, ct);
    }

    public async Task<CursorPage<PostDto>> ListByUserAsync(Guid userId, CursorQuery query, CancellationToken ct)
    {
        await cursorValidator.ValidateAndThrowAsync(query, ct);
        return await PageAsync(new PostFilter(AuthorUserId: userId), query.Cursor, query.Limit, ct);
    }

    public async Task<CursorPage<PostDto>> ListByShopAsync(Guid shopId, CursorQuery query, CancellationToken ct)
    {
        await cursorValidator.ValidateAndThrowAsync(query, ct);
        return await PageAsync(new PostFilter(ShopId: shopId), query.Cursor, query.Limit, ct);
    }

    public async Task<CursorPage<PostDto>> ListByPlaceAsync(Guid placeId, CursorQuery query, CancellationToken ct)
    {
        await cursorValidator.ValidateAndThrowAsync(query, ct);
        return await PageAsync(new PostFilter(PlaceId: placeId), query.Cursor, query.Limit, ct);
    }

    // ---------- Đăng, sửa, xóa ----------

    /// <summary>
    /// BR-SOC-01: hiện ngay. BR-SOC-02: Member đăng review (địa điểm, 1–5 sao), recommend (địa điểm), repost.
    /// BR-SOC-15: Shop chỉ đăng shop_intro (dưới danh nghĩa quán, gắn địa điểm của quán, BR-PLC-06) và repost; không review,
    /// recommend, kể cả về quán khác. Loại bài theo vai trò kiểm trước bước kiểm dữ liệu, nên Shop gửi review (có hay không có
    /// sao) đều nhận SOC_POST_TYPE_NOT_ALLOWED.
    /// BR-SOC-04, BR-SOC-13: repost trỏ về bài gốc đầu tiên; tác giả bài gốc nhận thông báo "repost".
    /// BR-SOC-05: người, quán được nhắc nhận thông báo.
    /// </summary>
    public async Task<PostDto> CreateAsync(CreatePostRequest request, CancellationToken ct)
    {
        var (me, shop) = await access.RequireWriterAsync(ct);
        var allowed = shop is null
            ? request.PostType is "review" or "recommend" or "repost"
            : request.PostType is "shop_intro" or "repost";
        if (!allowed && request.PostType is "review" or "recommend" or "shop_intro")
        {
            throw new ForbiddenException(
                "SOC_POST_TYPE_NOT_ALLOWED", "Member đăng review, recommend, repost; Shop đăng shop_intro, repost.");
        }

        await createValidator.ValidateAndThrowAsync(request, ct);
        var type = request.PostType switch
        {
            "review" => PostType.Review,
            "recommend" => PostType.Recommend,
            "shop_intro" => PostType.ShopIntro,
            _ => PostType.Repost,
        };

        var now = clock.GetUtcNow().UtcDateTime;
        var post = new Post
        {
            UserId = me,
            ShopId = shop?.Id,
            PostType = type,
            Content = string.IsNullOrWhiteSpace(request.Content) ? null : request.Content.Trim(),
            Rating = type == PostType.Review ? request.Rating : null,
            Status = PostStatus.Visible,
            CreatedAt = now,
        };

        Post? original = null;
        switch (type)
        {
            case PostType.Review or PostType.Recommend:
                var place = await places.GetByIdAsync(request.PlaceId!.Value, ct);
                if (place is not { Status: PlaceStatus.Active })
                {
                    throw new AppException("SOC_INVALID_PLACE", "Địa điểm không tồn tại hoặc chưa hoạt động.");
                }

                post.PlaceId = place.Id;
                break;
            case PostType.ShopIntro:
                post.PlaceId = shop!.PlaceId;
                break;
            case PostType.Repost:
                original = await GetRepostRootAsync(request.OriginalPostId!.Value, ct);
                post.OriginalPostId = original.Id;
                break;
        }

        social.AddPost(post);
        if (request.ImageUrls is { Count: > 0 } urls)
        {
            await social.ReplaceImagesAsync(post.Id, urls, now, ct);
        }

        if (request.Mentions is { } mentions)
        {
            await mentionWriter.SyncAsync(me, post.Id, null, mentions, ct);
        }

        if (original is not null)
        {
            await notifier.NotifyAsync(original.UserId, me, NotificationType.Repost, NotificationTargetType.Post, post.Id, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(post.Id, ct);
    }

    /// <summary>UC-SOC-04. BR-SOC-06: chỉ người mới được nhắc nhận thông báo. Bài bị Staff ẩn thì không sửa được.</summary>
    public async Task<PostDto> UpdateAsync(Guid id, UpdatePostRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);
        var (me, _) = await access.RequireWriterAsync(ct);
        var post = await GetOwnPostAsync(id, me, ct);
        if (post.Status == PostStatus.Hidden)
        {
            throw PostHidden();
        }

        if (request.Rating is not null && post.PostType != PostType.Review)
        {
            throw new AppException("SOC_INVALID_POST", "Chỉ bài review có chấm sao.");
        }

        if (request.ImageUrls is { Count: > 0 } && post.PostType == PostType.Repost)
        {
            throw new AppException("SOC_INVALID_POST", "Repost không có ảnh.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (request.Content is not null)
        {
            post.Content = string.IsNullOrWhiteSpace(request.Content) ? null : request.Content.Trim();
        }

        if (request.Rating is { } rating)
        {
            post.Rating = rating;
        }

        if (request.ImageUrls is { } urls)
        {
            await social.ReplaceImagesAsync(post.Id, urls, now, ct);
        }

        if (post.PostType != PostType.Repost && post.Content is null)
        {
            var hasImages = request.ImageUrls is { } newUrls
                ? newUrls.Count > 0
                : (await social.GetImagesAsync([post.Id], ct)).ContainsKey(post.Id);
            if (!hasImages)
            {
                throw new AppException("SOC_INVALID_POST", "Bài cần có nội dung hoặc ít nhất một ảnh.");
            }
        }

        if (request.Mentions is { } mentions)
        {
            await mentionWriter.SyncAsync(me, post.Id, null, mentions, ct);
        }

        // Sửa ảnh, nhắc tên cũng tính là sửa bài.
        post.UpdatedAt = now;
        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(post.Id, ct);
    }

    /// <summary>BR-SOC-07: xóa mềm, bài vào thùng rác.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var (me, _) = await access.RequireWriterAsync(ct);
        var post = await GetOwnPostAsync(id, me, ct);
        post.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>BR-SOC-07: bài xóa trong thời hạn (mặc định 30 ngày); bài bị Staff ẩn thì không khôi phục được.</summary>
    public async Task<CursorPage<TrashPostDto>> ListTrashAsync(CursorQuery query, CancellationToken ct)
    {
        await cursorValidator.ValidateAndThrowAsync(query, ct);
        var (me, _) = await access.RequireWriterAsync(ct);
        var days = await settings.GetRequiredAsync<int>(TrashRetentionDaysKey, ct);
        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-days);
        var (beforeAt, beforeId) = SocialAccess.DecodeCursor(query.Cursor);

        var rows = await social.ListTrashAsync(me, cutoff, beforeAt, beforeId, query.Limit + 1, ct);
        var page = rows.Take(query.Limit).ToList();
        var dtos = await views.BuildPostsAsync(access.Viewer, page, ct);
        var items = page.Zip(dtos, (p, d) => new TrashPostDto(
            d, p.DeletedAt!.Value, p.DeletedAt.Value.AddDays(days), p.Status != PostStatus.Hidden)).ToList();
        var next = rows.Count > query.Limit ? Cursor.Encode(page[^1].DeletedAt!.Value, page[^1].Id) : null;
        return new CursorPage<TrashPostDto>(items, next);
    }

    /// <summary>UC-SOC-05, BR-SOC-07, BR-ADM-08: khôi phục trong thời hạn; bài bị Staff ẩn thì không tự khôi phục được.</summary>
    public async Task<PostDto> RestoreAsync(Guid id, CancellationToken ct)
    {
        var (me, _) = await access.RequireWriterAsync(ct);
        var post = await social.GetPostIncludingDeletedForUpdateAsync(id, ct);
        if (post is null || post.UserId != me)
        {
            throw SocialAccess.PostNotFound();
        }

        if (post.DeletedAt is null)
        {
            throw new ConflictException("SOC_POST_NOT_DELETED", "Bài viết không nằm trong thùng rác.");
        }

        if (post.Status == PostStatus.Hidden)
        {
            throw PostHidden();
        }

        var days = await settings.GetRequiredAsync<int>(TrashRetentionDaysKey, ct);
        if (post.DeletedAt <= clock.GetUtcNow().UtcDateTime.AddDays(-days))
        {
            throw new ConflictException("SOC_RESTORE_EXPIRED", $"Bài đã quá {days} ngày trong thùng rác, không khôi phục được.");
        }

        post.DeletedAt = null;
        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(post.Id, ct);
    }

    // ---------- Lưu bài (UC-SOC-09, Member) ----------

    /// <summary>Lưu lại bài đã lưu thì không lỗi.</summary>
    public async Task SaveAsync(Guid postId, CancellationToken ct)
    {
        var me = access.RequireMember();
        if ((await social.GetVisiblePostsAsync(access.Viewer, [postId], ct)).Count == 0)
        {
            throw SocialAccess.PostNotFound();
        }

        if (await social.GetSavedForUpdateAsync(me, postId, ct) is not null)
        {
            return;
        }

        social.AddSaved(new SavedPost { UserId = me, PostId = postId, CreatedAt = clock.GetUtcNow().UtcDateTime });
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "pk_saved_posts")
        {
        }
    }

    public async Task UnsaveAsync(Guid postId, CancellationToken ct)
    {
        var me = access.RequireMember();
        if (await social.GetSavedForUpdateAsync(me, postId, ct) is { } saved)
        {
            social.RemoveSaved(saved);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    /// <summary>Bài đã lưu mà nay bị xóa, bị ẩn hoặc không còn xem được thì không hiện.</summary>
    public async Task<PageResult<PostDto>> ListSavedAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var me = access.RequireMember();
        var rows = await social.ListSavedAsync(access.Viewer, me, page.Skip, page.Take, ct);
        var dtos = await views.BuildPostsAsync(access.Viewer, rows.Take(page.PageSize).ToList(), ct);
        return new PageResult<PostDto>(dtos, page.Page, page.PageSize, rows.Count > page.PageSize);
    }

    // ---------- Phụ ----------

    private async Task<CursorPage<PostDto>> PageAsync(PostFilter filter, string? cursor, int limit, CancellationToken ct)
    {
        var (beforeAt, beforeId) = SocialAccess.DecodeCursor(cursor);
        var rows = await social.ListPostsAsync(access.Viewer, filter, beforeAt, beforeId, limit + 1, ct);
        var page = rows.Take(limit).ToList();
        var items = await views.BuildPostsAsync(access.Viewer, page, ct);
        var next = rows.Count > limit ? Cursor.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return new CursorPage<PostDto>(items, next);
    }

    /// <summary>Bài gốc đầu tiên của chuỗi repost; phải còn xem được với người repost.</summary>
    private async Task<Post> GetRepostRootAsync(Guid originalId, CancellationToken ct)
    {
        var viewer = access.Viewer;
        var original = (await social.GetVisiblePostsAsync(viewer, [originalId], ct)).FirstOrDefault()
            ?? throw OriginalNotFound();
        if (original.OriginalPostId is not { } rootId)
        {
            return original;
        }

        return (await social.GetVisiblePostsAsync(viewer, [rootId], ct)).FirstOrDefault() ?? throw OriginalNotFound();
    }

    private async Task<Post> GetOwnPostAsync(Guid id, Guid me, CancellationToken ct)
    {
        var post = await social.GetPostForUpdateAsync(id, ct);
        return post is not null && post.UserId == me ? post : throw SocialAccess.PostNotFound();
    }

    private static ConflictException PostHidden() =>
        new("SOC_POST_HIDDEN", "Bài viết đã bị Staff ẩn do vi phạm.");

    private static NotFoundException OriginalNotFound() =>
        new("SOC_ORIGINAL_NOT_FOUND", "Bài gốc không còn để chia sẻ.");
}
