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

/// <summary>
/// Bảng users (ERD bản 12). Mật khẩu và liên kết Google, Facebook do Amazon Cognito giữ;
/// bảng này không có cột mật khẩu. Vai trò và trạng thái đọc từ đây, không từ token.
/// </summary>
public class User : Entity, ISoftDeletable, IHasUpdatedAt
{
    /// <summary>Claim "sub" của Cognito; mỗi tài khoản Cognito ứng với đúng một dòng users.</summary>
    public required string CognitoSub { get; set; }

    public required string Email { get; set; }
    public DateTime? EmailVerifiedAt { get; set; }

    /// <summary>Tùy chọn (BR-ACC-13, BR-ACC-14). Lưu dạng quốc tế, ví dụ +84...</summary>
    public string? Phone { get; set; }
    public DateTime? PhoneVerifiedAt { get; set; }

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
