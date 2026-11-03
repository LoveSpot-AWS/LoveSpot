namespace Lovespot.DataAccess.Entities;

public enum UserRole
{
    Member,
    Shop,
    Staff,
    Admin,
}

/// <summary>BR-ACC-04.</summary>
public enum UserStatus
{
    Active,
    Deactivated,
    Suspended,
    Banned,
}

/// <summary>Bảng users (ERD bản 12).</summary>
public class User : Entity, ISoftDeletable, IHasUpdatedAt
{
    public required string Email { get; set; }
    public DateTime? EmailVerifiedAt { get; set; }

    /// <summary>Tùy chọn khi đăng ký (BR-ACC-13, BR-ACC-14). Lưu dạng quốc tế, ví dụ +84...</summary>
    public string? Phone { get; set; }
    public DateTime? PhoneVerifiedAt { get; set; }

    /// <summary>
    /// Rỗng với tài khoản chỉ đăng nhập Google, Facebook.
    /// Lưu ý: cho phép rỗng là đề xuất chưa duyệt (tài liệu kiến trúc, mục 7).
    /// </summary>
    public string? PasswordHash { get; set; }

    public required string FullName { get; set; }
    public string? AvatarUrl { get; set; }
    public int GenderId { get; set; }
    public DateOnly BirthDate { get; set; }
    public string? Bio { get; set; }
    public UserRole Role { get; set; } = UserRole.Member;
    public UserStatus Status { get; set; } = UserStatus.Active;
    public DateTime? DeactivatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}
