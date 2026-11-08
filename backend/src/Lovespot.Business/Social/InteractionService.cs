using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Social;

public interface IInteractionService
{
    Task<CursorPage<CommentDto>> ListCommentsAsync(Guid postId, CursorQuery query, CancellationToken ct);
    Task<CursorPage<CommentDto>> ListRepliesAsync(Guid commentId, CursorQuery query, CancellationToken ct);
    Task<CommentDto> CommentAsync(Guid postId, CreateCommentRequest request, CancellationToken ct);
    Task<CommentDto> UpdateCommentAsync(Guid commentId, UpdateCommentRequest request, CancellationToken ct);
    Task DeleteCommentAsync(Guid commentId, CancellationToken ct);
    Task ReactToPostAsync(Guid postId, ReactRequest request, CancellationToken ct);
    Task RemovePostReactionAsync(Guid postId, CancellationToken ct);
    Task ReactToCommentAsync(Guid commentId, ReactRequest request, CancellationToken ct);
    Task RemoveCommentReactionAsync(Guid commentId, CancellationToken ct);
    Task<CursorPage<MentionItemDto>> ListMyMentionsAsync(CursorQuery query, CancellationToken ct);
    Task RemoveMyMentionAsync(Guid mentionId, CancellationToken ct);
}

/// <summary>UC-SOC-06 Reaction, UC-SOC-07 Bình luận, UC-SOC-10 Nhắc tên, UC-SOC-11 Gỡ nhắc tên.</summary>
public sealed class InteractionService(
    SocialAccess access,
    SocialViewBuilder views,
    MentionWriter mentionWriter,
    ISocialRepository social,
    IShopRepository shops,
    INotifier notifier,
    INotificationDispatcher dispatcher,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<CreateCommentRequest> createValidator,
    IValidator<UpdateCommentRequest> updateValidator,
    IValidator<CursorQuery> cursorValidator) : IInteractionService
{
    // ---------- Bình luận ----------

    /// <summary>Bình luận gốc, cũ nhất trước; bình luận đã xóa mà còn trả lời thì hiện "Bình luận đã bị xóa" (BR-SOC-11).</summary>
    public async Task<CursorPage<CommentDto>> ListCommentsAsync(Guid postId, CursorQuery query, CancellationToken ct)
    {
        await cursorValidator.ValidateAndThrowAsync(query, ct);
        await GetVisiblePostAsync(postId, ct);
        var (afterAt, afterId) = SocialAccess.DecodeCursor(query.Cursor);
        var rows = await social.ListTopCommentsAsync(access.Viewer, postId, afterAt, afterId, query.Limit + 1, ct);
        return await PageAsync(rows, query.Limit, withReplyCounts: true, ct);
    }

    public async Task<CursorPage<CommentDto>> ListRepliesAsync(Guid commentId, CursorQuery query, CancellationToken ct)
    {
        await cursorValidator.ValidateAndThrowAsync(query, ct);
        var parent = await social.GetCommentIncludingDeletedAsync(commentId, ct) ?? throw SocialAccess.CommentNotFound();
        await GetVisiblePostAsync(parent.PostId, ct);
        var (afterAt, afterId) = SocialAccess.DecodeCursor(query.Cursor);
        var rows = await social.ListRepliesAsync(access.Viewer, commentId, afterAt, afterId, query.Limit + 1, ct);
        return await PageAsync(rows, query.Limit, withReplyCounts: false, ct);
    }

    /// <summary>
    /// UC-SOC-07: Member, Shop bình luận. BR-SOC-11: hai cấp, trả lời một câu trả lời thì gắn vào bình luận gốc.
    /// Chủ bài nhận "comment"; người được trả lời nhận "reply" (chủ bài cũng là người được trả lời thì chỉ nhận "reply").
    /// BR-SOC-05: người, quán được nhắc nhận "mention".
    /// </summary>
    public async Task<CommentDto> CommentAsync(Guid postId, CreateCommentRequest request, CancellationToken ct)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);
        var (me, _) = await access.RequireWriterAsync(ct);
        var post = await GetVisiblePostAsync(postId, ct);

        Comment? parent = null;
        Guid? repliedTo = null;
        if (request.ParentCommentId is { } parentId)
        {
            parent = await social.GetVisibleCommentAsync(access.Viewer, parentId, ct);
            if (parent is null || parent.PostId != post.Id)
            {
                throw SocialAccess.CommentNotFound();
            }

            // Người được trả lời là tác giả của bình luận được bấm "trả lời", kể cả khi đó là một câu trả lời.
            repliedTo = parent.UserId;
            if (parent.ParentCommentId is { } rootId)
            {
                parent = await social.GetCommentIncludingDeletedAsync(rootId, ct) ?? throw SocialAccess.CommentNotFound();
            }
        }

        var comment = new Comment
        {
            PostId = post.Id,
            UserId = me,
            ParentCommentId = parent?.Id,
            Content = request.Content!.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        social.AddComment(comment);

        if (request.Mentions is { } mentions)
        {
            await mentionWriter.SyncAsync(me, null, comment.Id, mentions, ct);
        }

        if (repliedTo is { } replyRecipient)
        {
            await notifier.NotifyAsync(replyRecipient, me, NotificationType.Reply, NotificationTargetType.Comment, comment.Id, ct);
        }

        if (post.UserId != repliedTo)
        {
            await notifier.NotifyAsync(post.UserId, me, NotificationType.Comment, NotificationTargetType.Comment, comment.Id, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return await GetCommentDtoAsync(comment.Id, ct);
    }

    /// <summary>BR-SOC-06: sửa bình luận chỉ gửi thông báo cho người mới được nhắc.</summary>
    public async Task<CommentDto> UpdateCommentAsync(Guid commentId, UpdateCommentRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);
        var (me, _) = await access.RequireWriterAsync(ct);
        var comment = await social.GetCommentForUpdateAsync(commentId, ct);
        if (comment is null || comment.UserId != me)
        {
            throw SocialAccess.CommentNotFound();
        }

        await GetVisiblePostAsync(comment.PostId, ct);
        if (request.Content is not null)
        {
            comment.Content = request.Content.Trim();
        }

        if (request.Mentions is { } mentions)
        {
            await mentionWriter.SyncAsync(me, null, comment.Id, mentions, ct);
        }

        comment.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
        return await GetCommentDtoAsync(comment.Id, ct);
    }

    /// <summary>BR-SOC-11: tác giả bình luận, hoặc chủ bài với bình luận trên bài của mình, xóa được; xóa mềm.</summary>
    public async Task DeleteCommentAsync(Guid commentId, CancellationToken ct)
    {
        var (me, _) = await access.RequireWriterAsync(ct);
        var comment = await social.GetCommentForUpdateAsync(commentId, ct) ?? throw SocialAccess.CommentNotFound();
        if (comment.UserId != me)
        {
            var post = await social.GetPostIncludingDeletedForUpdateAsync(comment.PostId, ct);
            if (post?.UserId != me)
            {
                throw SocialAccess.CommentNotFound();
            }
        }

        comment.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
    }

    // ---------- Reaction (Member) ----------

    /// <summary>
    /// BR-SOC-03: mỗi người một reaction trên mỗi bài; đổi loại thì cập nhật, không thông báo lại. Lần thả đầu thì chủ bài
    /// nhận "reaction". Chạy dưới khóa theo (người, bài): request trùng không tạo hai thông báo.
    /// </summary>
    public async Task ReactToPostAsync(Guid postId, ReactRequest request, CancellationToken ct)
    {
        var me = access.RequireMember();
        await EnsureReactionTypeAsync(request.ReactionTypeId, ct);
        var post = await GetVisiblePostAsync(postId, ct);
        await ReactAsync(
            PairLock.Key("react-post", me, post.Id),
            c => social.GetPostReactionForUpdateAsync(me, post.Id, c),
            () => new Reaction { UserId = me, PostId = post.Id },
            request.ReactionTypeId, post.UserId, NotificationTargetType.Post, post.Id,
            "ix_reactions_user_id_post_id", ct);
    }

    public async Task RemovePostReactionAsync(Guid postId, CancellationToken ct)
    {
        var me = access.RequireMember();
        if (await social.GetPostReactionForUpdateAsync(me, postId, ct) is { } reaction)
        {
            social.RemoveReaction(reaction);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    /// <summary>BR-SOC-03 trên bình luận; lần thả đầu thì tác giả bình luận nhận "reaction".</summary>
    public async Task ReactToCommentAsync(Guid commentId, ReactRequest request, CancellationToken ct)
    {
        var me = access.RequireMember();
        await EnsureReactionTypeAsync(request.ReactionTypeId, ct);
        var comment = await social.GetVisibleCommentAsync(access.Viewer, commentId, ct) ?? throw SocialAccess.CommentNotFound();
        await GetVisiblePostAsync(comment.PostId, ct);
        await ReactAsync(
            PairLock.Key("react-comment", me, comment.Id),
            c => social.GetCommentReactionForUpdateAsync(me, comment.Id, c),
            () => new Reaction { UserId = me, CommentId = comment.Id },
            request.ReactionTypeId, comment.UserId, NotificationTargetType.Comment, comment.Id,
            "ix_reactions_user_id_comment_id", ct);
    }

    public async Task RemoveCommentReactionAsync(Guid commentId, CancellationToken ct)
    {
        var me = access.RequireMember();
        if (await social.GetCommentReactionForUpdateAsync(me, commentId, ct) is { } reaction)
        {
            social.RemoveReaction(reaction);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    // ---------- Nhắc tên ----------

    /// <summary>
    /// Trang "được nhắc tới": Member là các lần mình được nhắc; Shop là các lần quán được nhắc.
    /// BR-SOC-08: không hiện bài, bình luận đã xóa hoặc bị ẩn. BR-SOC-09: nhắc tên đã tự gỡ không hiện.
    /// </summary>
    public async Task<CursorPage<MentionItemDto>> ListMyMentionsAsync(CursorQuery query, CancellationToken ct)
    {
        await cursorValidator.ValidateAndThrowAsync(query, ct);
        var (userId, shopId) = await MentionTargetAsync(ct);
        if (userId is null && shopId is null)
        {
            return new CursorPage<MentionItemDto>([], null);
        }

        var (beforeAt, beforeId) = SocialAccess.DecodeCursor(query.Cursor);
        var rows = await social.ListMentionsOfAsync(access.Viewer, userId, shopId, beforeAt, beforeId, query.Limit + 1, ct);
        var page = rows.Take(query.Limit).ToList();
        var items = await views.BuildMentionItemsAsync(page, ct);
        var next = rows.Count > query.Limit ? Cursor.Encode(page[^1].Mention.CreatedAt, page[^1].Mention.Id) : null;
        return new CursorPage<MentionItemDto>(items, next);
    }

    /// <summary>BR-SOC-09: người được nhắc tự gỡ tên mình; bài, bình luận giữ nguyên. Gỡ lại thì không lỗi.</summary>
    public async Task RemoveMyMentionAsync(Guid mentionId, CancellationToken ct)
    {
        var (userId, shopId) = await MentionTargetAsync(ct);
        var mention = await social.GetMentionForUpdateAsync(mentionId, ct);
        if (mention is null
            || !((userId is not null && mention.MentionedUserId == userId)
                 || (shopId is not null && mention.MentionedShopId == shopId)))
        {
            throw new NotFoundException("SOC_MENTION_NOT_FOUND", "Không tìm thấy lần nhắc tên.");
        }

        if (mention.RemovedAt is null)
        {
            mention.RemovedAt = clock.GetUtcNow().UtcDateTime;
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    // ---------- Phụ ----------

    private async Task<Post> GetVisiblePostAsync(Guid postId, CancellationToken ct) =>
        (await social.GetVisiblePostsAsync(access.Viewer, [postId], ct)).FirstOrDefault() ?? throw SocialAccess.PostNotFound();

    private async Task<CursorPage<CommentDto>> PageAsync(
        IReadOnlyList<Comment> rows, int limit, bool withReplyCounts, CancellationToken ct)
    {
        var page = rows.Take(limit).ToList();
        var items = await views.BuildCommentsAsync(access.Viewer, page, withReplyCounts, ct);
        var next = rows.Count > limit ? Cursor.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return new CursorPage<CommentDto>(items, next);
    }

    private async Task<CommentDto> GetCommentDtoAsync(Guid id, CancellationToken ct)
    {
        var comment = await social.GetCommentIncludingDeletedAsync(id, ct) ?? throw SocialAccess.CommentNotFound();
        return (await views.BuildCommentsAsync(access.Viewer, [comment], withReplyCounts: comment.ParentCommentId is null, ct))[0];
    }

    private async Task EnsureReactionTypeAsync(int reactionTypeId, CancellationToken ct)
    {
        var types = await social.GetReactionTypesAsync(activeOnly: true, ct);
        if (types.All(t => t.Id != reactionTypeId))
        {
            throw new AppException("SOC_INVALID_REACTION", "Loại reaction không hợp lệ.");
        }
    }

    private async Task ReactAsync(
        long lockKey,
        Func<CancellationToken, Task<Reaction?>> findExisting,
        Func<Reaction> create,
        int reactionTypeId,
        Guid ownerId,
        NotificationTargetType targetType,
        Guid targetId,
        string uniqueIndex,
        CancellationToken ct)
    {
        try
        {
            await locks.RunAsync(lockKey, async c =>
            {
                if (await findExisting(c) is { } existing)
                {
                    existing.ReactionTypeId = reactionTypeId;
                    return;
                }

                var reaction = create();
                reaction.ReactionTypeId = reactionTypeId;
                reaction.CreatedAt = clock.GetUtcNow().UtcDateTime;
                social.AddReaction(reaction);
                await notifier.NotifyAsync(ownerId, access.UserId, NotificationType.Reaction, targetType, targetId, c);
            }, ct);
        }
        // Dòng được chèn ngoài khóa (không qua API này): coi như đã thả, bỏ thông báo chờ đẩy.
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == uniqueIndex)
        {
            dispatcher.DiscardPending();
        }
    }

    /// <summary>Member: chính mình. Shop: quán của mình (nếu đã có đơn đăng ký).</summary>
    private async Task<(Guid? UserId, Guid? ShopId)> MentionTargetAsync(CancellationToken ct)
    {
        var me = access.UserId!.Value;
        return access.Role switch
        {
            Roles.Member => (me, null),
            Roles.Shop => (null, (await shops.GetByOwnerAsync(me, ct))?.Id),
            _ => throw new ForbiddenException("SOC_ROLE_NOT_ALLOWED", "Chức năng chỉ dành cho Member và Shop."),
        };
    }
}
