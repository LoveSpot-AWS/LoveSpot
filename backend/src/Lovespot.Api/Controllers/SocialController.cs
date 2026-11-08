using Lovespot.Business.Common;
using Lovespot.Business.Social;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

// Module Social (UC-SOC). Xem bài: Guest xem được (UC-SOC-01). Viết, tương tác: tài khoản active; vai trò kiểm tra ở Business.

/// <summary>Xem bài, bình luận: Guest xem được; đăng nhập thì ẩn thêm người đã chặn nhau.</summary>
[ApiController]
[AllowAnonymous]
public sealed class SocialReadController(IPostService posts, IInteractionService interactions) : ControllerBase
{
    /// <summary>scope: all (mặc định) hoặc following (cần đăng nhập) (BR-SOC-10).</summary>
    [HttpGet("api/feed")]
    public Task<CursorPage<PostDto>> Feed([FromQuery] FeedQuery query, CancellationToken ct) => posts.FeedAsync(query, ct);

    [HttpGet("api/posts/{id:guid}")]
    public Task<PostDto> Get(Guid id, CancellationToken ct) => posts.GetAsync(id, ct);

    [HttpGet("api/users/{userId:guid}/posts")]
    public Task<CursorPage<PostDto>> ByUser(Guid userId, [FromQuery] CursorQuery query, CancellationToken ct) =>
        posts.ListByUserAsync(userId, query, ct);

    [HttpGet("api/shops/{shopId:guid}/posts")]
    public Task<CursorPage<PostDto>> ByShop(Guid shopId, [FromQuery] CursorQuery query, CancellationToken ct) =>
        posts.ListByShopAsync(shopId, query, ct);

    [HttpGet("api/places/{placeId:guid}/posts")]
    public Task<CursorPage<PostDto>> ByPlace(Guid placeId, [FromQuery] CursorQuery query, CancellationToken ct) =>
        posts.ListByPlaceAsync(placeId, query, ct);

    /// <summary>Bình luận gốc, cũ nhất trước (BR-SOC-11).</summary>
    [HttpGet("api/posts/{id:guid}/comments")]
    public Task<CursorPage<CommentDto>> Comments(Guid id, [FromQuery] CursorQuery query, CancellationToken ct) =>
        interactions.ListCommentsAsync(id, query, ct);

    [HttpGet("api/comments/{id:guid}/replies")]
    public Task<CursorPage<CommentDto>> Replies(Guid id, [FromQuery] CursorQuery query, CancellationToken ct) =>
        interactions.ListRepliesAsync(id, query, ct);

    [HttpGet("api/reaction-types")]
    public Task<IReadOnlyList<ReactionTypeDto>> ReactionTypes(CancellationToken ct) => posts.GetReactionTypesAsync(ct);
}

/// <summary>Đăng, sửa, xóa, khôi phục bài; lưu bài.</summary>
[ApiController]
[Authorize]
public sealed class PostsController(IPostService posts) : ControllerBase
{
    [HttpPost("api/posts")]
    public Task<PostDto> Create(CreatePostRequest request, CancellationToken ct) => posts.CreateAsync(request, ct);

    [HttpPatch("api/posts/{id:guid}")]
    public Task<PostDto> Update(Guid id, UpdatePostRequest request, CancellationToken ct) => posts.UpdateAsync(id, request, ct);

    /// <summary>Xóa mềm, bài vào thùng rác (BR-SOC-07).</summary>
    [HttpDelete("api/posts/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await posts.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("api/me/trash")]
    public Task<CursorPage<TrashPostDto>> Trash([FromQuery] CursorQuery query, CancellationToken ct) =>
        posts.ListTrashAsync(query, ct);

    [HttpPost("api/posts/{id:guid}/restore")]
    public Task<PostDto> Restore(Guid id, CancellationToken ct) => posts.RestoreAsync(id, ct);

    [HttpPut("api/me/saved-posts/{postId:guid}")]
    public async Task<IActionResult> Save(Guid postId, CancellationToken ct)
    {
        await posts.SaveAsync(postId, ct);
        return NoContent();
    }

    [HttpDelete("api/me/saved-posts/{postId:guid}")]
    public async Task<IActionResult> Unsave(Guid postId, CancellationToken ct)
    {
        await posts.UnsaveAsync(postId, ct);
        return NoContent();
    }

    [HttpGet("api/me/saved-posts")]
    public Task<PageResult<PostDto>> Saved([FromQuery] PageQuery page, CancellationToken ct) => posts.ListSavedAsync(page, ct);
}

/// <summary>Reaction, bình luận, nhắc tên.</summary>
[ApiController]
[Authorize]
public sealed class InteractionsController(IInteractionService interactions) : ControllerBase
{
    /// <summary>Thả hoặc đổi reaction (BR-SOC-03).</summary>
    [HttpPut("api/posts/{id:guid}/reaction")]
    public async Task<IActionResult> ReactPost(Guid id, ReactRequest request, CancellationToken ct)
    {
        await interactions.ReactToPostAsync(id, request, ct);
        return NoContent();
    }

    [HttpDelete("api/posts/{id:guid}/reaction")]
    public async Task<IActionResult> UnreactPost(Guid id, CancellationToken ct)
    {
        await interactions.RemovePostReactionAsync(id, ct);
        return NoContent();
    }

    [HttpPut("api/comments/{id:guid}/reaction")]
    public async Task<IActionResult> ReactComment(Guid id, ReactRequest request, CancellationToken ct)
    {
        await interactions.ReactToCommentAsync(id, request, ct);
        return NoContent();
    }

    [HttpDelete("api/comments/{id:guid}/reaction")]
    public async Task<IActionResult> UnreactComment(Guid id, CancellationToken ct)
    {
        await interactions.RemoveCommentReactionAsync(id, ct);
        return NoContent();
    }

    [HttpPost("api/posts/{id:guid}/comments")]
    public Task<CommentDto> Comment(Guid id, CreateCommentRequest request, CancellationToken ct) =>
        interactions.CommentAsync(id, request, ct);

    [HttpPatch("api/comments/{id:guid}")]
    public Task<CommentDto> UpdateComment(Guid id, UpdateCommentRequest request, CancellationToken ct) =>
        interactions.UpdateCommentAsync(id, request, ct);

    /// <summary>Tác giả bình luận, hoặc chủ bài (BR-SOC-11).</summary>
    [HttpDelete("api/comments/{id:guid}")]
    public async Task<IActionResult> DeleteComment(Guid id, CancellationToken ct)
    {
        await interactions.DeleteCommentAsync(id, ct);
        return NoContent();
    }

    /// <summary>Trang "được nhắc tới" (BR-SOC-08).</summary>
    [HttpGet("api/me/mentions")]
    public Task<CursorPage<MentionItemDto>> Mentions([FromQuery] CursorQuery query, CancellationToken ct) =>
        interactions.ListMyMentionsAsync(query, ct);

    /// <summary>Gỡ tên mình khỏi bài hoặc bình luận của người khác (BR-SOC-09).</summary>
    [HttpDelete("api/mentions/{id:guid}")]
    public async Task<IActionResult> RemoveMention(Guid id, CancellationToken ct)
    {
        await interactions.RemoveMyMentionAsync(id, ct);
        return NoContent();
    }
}
