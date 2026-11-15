using FluentValidation;

namespace Lovespot.Business.Social;

// ---------- DTO ----------

/// <summary>
/// Tác giả bài hoặc bình luận. Kind "user": Id là users.id. Kind "shop": Id là shops.id, UserId là tài khoản chủ quán;
/// tên và ảnh là tên doanh nghiệp và ảnh đầu tiên của địa điểm (BR-PLC-06).
/// </summary>
public sealed record AuthorDto(string Kind, Guid Id, Guid UserId, string Name, string? ImageUrl);

public sealed record PostPlaceDto(Guid Id, string Name, string Address);

/// <param name="Kind">"user" hoặc "shop".</param>
/// <param name="TargetId">users.id hoặc shops.id của người, quán được nhắc.</param>
public sealed record MentionDto(Guid Id, string Kind, Guid TargetId, string Name);

public sealed record ReactionCountDto(int ReactionTypeId, string Code, int Count);

public sealed record ReactionTypeDto(int Id, string Code, string Name, string? IconUrl);

/// <param name="PostType">"review", "recommend", "shop_intro" hoặc "repost".</param>
/// <param name="Rating">1–5, chỉ bài review của người dùng (BR-SOC-02).</param>
/// <param name="OriginalPost">Bài gốc của repost; null khi không phải repost hoặc bài gốc không còn.</param>
/// <param name="OriginalUnavailable">Repost mà bài gốc đã xóa, bị ẩn hoặc không xem được: hiện "Bài viết không còn" (BR-SOC-13).</param>
/// <param name="MyReactionTypeId">Reaction của người xem; null với Guest hoặc khi chưa thả.</param>
public sealed record PostDto(
    Guid Id,
    string PostType,
    AuthorDto Author,
    PostPlaceDto? Place,
    string? Content,
    int? Rating,
    IReadOnlyList<string> Images,
    IReadOnlyList<MentionDto> Mentions,
    IReadOnlyList<ReactionCountDto> Reactions,
    int CommentCount,
    int? MyReactionTypeId,
    bool Saved,
    PostDto? OriginalPost,
    bool OriginalUnavailable,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

/// <param name="Restorable">false khi đã quá hạn hoặc bài bị Staff ẩn (BR-SOC-07).</param>
public sealed record TrashPostDto(PostDto Post, DateTime DeletedAt, DateTime RestorableUntil, bool Restorable);

/// <param name="Author">Null khi bình luận đã bị xóa (hiện "Bình luận đã bị xóa", BR-SOC-11).</param>
/// <param name="Content">Null khi bình luận đã bị xóa.</param>
public sealed record CommentDto(
    Guid Id,
    Guid PostId,
    Guid? ParentCommentId,
    AuthorDto? Author,
    string? Content,
    bool IsDeleted,
    IReadOnlyList<MentionDto> Mentions,
    IReadOnlyList<ReactionCountDto> Reactions,
    int? MyReactionTypeId,
    int ReplyCount,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

/// <param name="SourceType">"post" hoặc "comment".</param>
/// <param name="Excerpt">200 ký tự đầu của bài hoặc bình luận.</param>
public sealed record MentionItemDto(
    Guid MentionId, string SourceType, Guid PostId, Guid? CommentId, AuthorDto Author, string? Excerpt, DateTime CreatedAt);

// ---------- Request ----------

/// <summary>Người dùng và quán được nhắc tên; web gửi danh sách id, server không đọc ký tự @ trong nội dung.</summary>
public sealed record MentionsRequest(IReadOnlyList<Guid>? UserIds, IReadOnlyList<Guid>? ShopIds);

/// <param name="PostType">Member: "review", "recommend", "repost". Shop: "shop_intro", "repost" (BR-SOC-15).</param>
/// <param name="PlaceId">Bắt buộc với review, recommend; shop_intro tự gán quán của Shop.</param>
/// <param name="OriginalPostId">Bắt buộc với repost.</param>
public sealed record CreatePostRequest(
    string? PostType,
    string? Content,
    int? Rating,
    Guid? PlaceId,
    Guid? OriginalPostId,
    IReadOnlyList<string>? ImageUrls,
    MentionsRequest? Mentions);

/// <summary>Trường null thì giữ nguyên. Không đổi loại bài, địa điểm, bài gốc.</summary>
public sealed record UpdatePostRequest(
    string? Content,
    int? Rating,
    IReadOnlyList<string>? ImageUrls,
    MentionsRequest? Mentions);

public sealed record ReactRequest(int ReactionTypeId);

/// <param name="ParentCommentId">Trả lời bình luận; trả lời một câu trả lời thì gắn vào bình luận gốc (BR-SOC-11).</param>
public sealed record CreateCommentRequest(string? Content, Guid? ParentCommentId, MentionsRequest? Mentions);

/// <summary>Trường null thì giữ nguyên.</summary>
public sealed record UpdateCommentRequest(string? Content, MentionsRequest? Mentions);

/// <param name="Scope">"all" (mặc định) hoặc "following" (BR-SOC-10).</param>
public sealed record FeedQuery(string? Scope = null, string? Cursor = null, int Limit = 20);

public sealed record CursorQuery(string? Cursor = null, int Limit = 20);

// ---------- Validation ----------

internal static class SocialLimits
{
    public const int PostContentMax = 5000;
    public const int CommentContentMax = 2000;
    public const int ImagesMax = 10;
    public const int MentionsMax = 20;

    public static bool ValidUrls(IReadOnlyList<string>? urls) => urls is null || urls.All(u =>
        u.Length <= 500 && Uri.TryCreate(u, UriKind.Absolute, out var uri) && (uri.Scheme == "https" || uri.Scheme == "http"));

    public static bool ValidMentions(MentionsRequest? m)
    {
        if (m is null)
        {
            return true;
        }

        var users = m.UserIds ?? [];
        var shops = m.ShopIds ?? [];
        return users.Count + shops.Count <= MentionsMax
            && users.Distinct().Count() == users.Count
            && shops.Distinct().Count() == shops.Count;
    }
}

public sealed class CreatePostRequestValidator : AbstractValidator<CreatePostRequest>
{
    public CreatePostRequestValidator()
    {
        RuleFor(x => x.PostType).Must(t => t is "review" or "recommend" or "shop_intro" or "repost")
            .WithMessage("Loại bài là review, recommend, shop_intro hoặc repost.");
        RuleFor(x => x.Content).MaximumLength(SocialLimits.PostContentMax);
        RuleFor(x => x.ImageUrls).Must(u => u is null || u.Count <= SocialLimits.ImagesMax)
            .WithMessage($"Tối đa {SocialLimits.ImagesMax} ảnh.");
        RuleFor(x => x.ImageUrls).Must(SocialLimits.ValidUrls).WithMessage("Ảnh phải là URL http hoặc https.");
        RuleFor(x => x.Mentions).Must(SocialLimits.ValidMentions)
            .WithMessage($"Nhắc tên tối đa {SocialLimits.MentionsMax}, không trùng.");

        // BR-SOC-02: chỉ review có sao 1–5; review, recommend gắn địa điểm.
        When(x => x.PostType == "review", () =>
        {
            RuleFor(x => x.Rating).NotNull().InclusiveBetween(1, 5).WithMessage("Bài review cần chấm 1–5 sao.");
            RuleFor(x => x.PlaceId).NotNull().WithMessage("Bài review cần gắn địa điểm.");
        });
        When(x => x.PostType == "recommend", () =>
            RuleFor(x => x.PlaceId).NotNull().WithMessage("Bài recommend cần gắn địa điểm."));
        When(x => x.PostType != "review", () =>
            RuleFor(x => x.Rating).Null().WithMessage("Chỉ bài review có chấm sao."));
        When(x => x.PostType is "review" or "recommend" or "shop_intro", () =>
            RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Content) || x.ImageUrls is { Count: > 0 })
                .WithName("Content").WithMessage("Bài cần có nội dung hoặc ít nhất một ảnh."));

        // BR-SOC-04: repost trỏ bài gốc, kèm lời bình riêng (có thể trống), không có ảnh và địa điểm.
        When(x => x.PostType == "repost", () =>
        {
            RuleFor(x => x.OriginalPostId).NotNull().WithMessage("Repost cần bài gốc.");
            RuleFor(x => x.PlaceId).Null().WithMessage("Repost không gắn địa điểm.");
            RuleFor(x => x.ImageUrls).Must(u => u is null || u.Count == 0).WithMessage("Repost không có ảnh.");
        });
        When(x => x.PostType != "repost", () =>
            RuleFor(x => x.OriginalPostId).Null().WithMessage("Chỉ repost có bài gốc."));
    }
}

public sealed class UpdatePostRequestValidator : AbstractValidator<UpdatePostRequest>
{
    public UpdatePostRequestValidator()
    {
        RuleFor(x => x.Content).MaximumLength(SocialLimits.PostContentMax);
        RuleFor(x => x.Rating).InclusiveBetween(1, 5).When(x => x.Rating is not null);
        RuleFor(x => x.ImageUrls).Must(u => u is null || u.Count <= SocialLimits.ImagesMax)
            .WithMessage($"Tối đa {SocialLimits.ImagesMax} ảnh.");
        RuleFor(x => x.ImageUrls).Must(SocialLimits.ValidUrls).WithMessage("Ảnh phải là URL http hoặc https.");
        RuleFor(x => x.Mentions).Must(SocialLimits.ValidMentions)
            .WithMessage($"Nhắc tên tối đa {SocialLimits.MentionsMax}, không trùng.");
    }
}

public sealed class CreateCommentRequestValidator : AbstractValidator<CreateCommentRequest>
{
    public CreateCommentRequestValidator()
    {
        RuleFor(x => x.Content).Must(c => c is not null && c.Trim().Length is >= 1 and <= SocialLimits.CommentContentMax)
            .WithMessage($"Bình luận từ 1 đến {SocialLimits.CommentContentMax} ký tự.");
        RuleFor(x => x.Mentions).Must(SocialLimits.ValidMentions)
            .WithMessage($"Nhắc tên tối đa {SocialLimits.MentionsMax}, không trùng.");
    }
}

public sealed class UpdateCommentRequestValidator : AbstractValidator<UpdateCommentRequest>
{
    public UpdateCommentRequestValidator()
    {
        RuleFor(x => x.Content).Must(c => c!.Trim().Length is >= 1 and <= SocialLimits.CommentContentMax)
            .When(x => x.Content is not null)
            .WithMessage($"Bình luận từ 1 đến {SocialLimits.CommentContentMax} ký tự.");
        RuleFor(x => x.Mentions).Must(SocialLimits.ValidMentions)
            .WithMessage($"Nhắc tên tối đa {SocialLimits.MentionsMax}, không trùng.");
    }
}

public sealed class FeedQueryValidator : AbstractValidator<FeedQuery>
{
    public FeedQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is null or "all" or "following").WithMessage("Scope là all hoặc following.");
        RuleFor(x => x.Limit).InclusiveBetween(1, 50);
    }
}

public sealed class CursorQueryValidator : AbstractValidator<CursorQuery>
{
    public CursorQueryValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 50);
}
