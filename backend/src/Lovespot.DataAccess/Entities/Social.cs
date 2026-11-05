namespace Lovespot.DataAccess.Entities;

// Module Social (UC-SOC): posts, post_images, reaction_types, reactions, comments, saved_posts, mentions (ERD bản 12).

/// <summary>BR-SOC-02.</summary>
public enum PostType
{
    Review,
    Recommend,
    ShopIntro,
    Repost,
}

/// <summary>hidden: Staff ẩn do vi phạm; người dùng không tự khôi phục được (BR-SOC-07).</summary>
public enum PostStatus
{
    Visible,
    Hidden,
}

/// <summary>
/// Bảng posts. Bài của Shop có shop_id (BR-PLC-06); repost trỏ original_post_id (BR-SOC-04).
/// Xóa bài là xóa mềm, bài vào thùng rác (BR-SOC-07).
/// </summary>
public class Post : Entity, ISoftDeletable, IHasUpdatedAt
{
    public Guid UserId { get; set; }
    public Guid? ShopId { get; set; }
    public Guid? PlaceId { get; set; }
    public Guid? OriginalPostId { get; set; }
    public PostType PostType { get; set; }
    public string? Content { get; set; }

    /// <summary>Chỉ bài review của người dùng có chấm sao (BR-SOC-02).</summary>
    public int? Rating { get; set; }

    public PostStatus Status { get; set; } = PostStatus.Visible;
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}

/// <summary>Bảng post_images.</summary>
public class PostImage : Entity
{
    public Guid PostId { get; set; }
    public required string Url { get; set; }
}

/// <summary>Bảng reaction_types: danh sách loại reaction do Admin quản lý (BR-SOC-03, SRS mục 12).</summary>
public class ReactionType
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? IconUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Bảng reactions: mỗi người một reaction trên mỗi bài hoặc bình luận; đổi loại thì cập nhật (BR-SOC-03).</summary>
public class Reaction : Entity, IHasUpdatedAt
{
    public Guid UserId { get; set; }
    public Guid? PostId { get; set; }
    public Guid? CommentId { get; set; }
    public int ReactionTypeId { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>Bảng comments: trả lời bình luận qua parent_comment_id (BR-SOC-04).</summary>
public class Comment : Entity, ISoftDeletable, IHasUpdatedAt
{
    public Guid PostId { get; set; }
    public Guid UserId { get; set; }
    public Guid? ParentCommentId { get; set; }
    public required string Content { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}

/// <summary>Bảng saved_posts, khóa ghép (user_id, post_id) (BR-SOC-04).</summary>
public class SavedPost
{
    public Guid UserId { get; set; }
    public Guid PostId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Bảng mentions: nhắc tên người dùng hoặc quán trong bài hoặc bình luận (BR-SOC-05).
/// Người được nhắc tự gỡ thì ghi removed_at, bài giữ nguyên (BR-SOC-09).
/// </summary>
public class Mention : Entity
{
    public Guid? PostId { get; set; }
    public Guid? CommentId { get; set; }
    public Guid? MentionedUserId { get; set; }
    public Guid? MentionedShopId { get; set; }
    public DateTime? RemovedAt { get; set; }
}
