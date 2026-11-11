namespace Lovespot.DataAccess.Entities;

// Module Accounts (UC-ACC): users, genders, user_seeking_genders, user_interests, consents (ERD bản 12).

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

    /// <summary>BR-ACC-15: bắt buộc với Member, để trống với tài khoản Shop, Staff, Admin.</summary>
    public int? GenderId { get; set; }

    /// <summary>BR-ACC-15: bắt buộc với Member; kiểm tra đủ 18 tuổi chỉ áp dụng cho Member (BR-ACC-14).</summary>
    public DateOnly? BirthDate { get; set; }

    public string? Bio { get; set; }
    public UserRole Role { get; set; } = UserRole.Member;
    public UserStatus Status { get; set; } = UserStatus.Active;
    public DateTime? DeactivatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}

/// <summary>
/// Bảng genders: danh mục giới tính mở rộng được mà không đổi cấu trúc (BR-ACC-03).
/// Theo ERD, bảng này không có created_at.
/// </summary>
public class Gender
{
    public int Id { get; set; }
    public required string Name { get; set; }
}

/// <summary>Bảng user_seeking_genders: một người chọn một hoặc nhiều giới tính muốn tìm (BR-MAT-01).</summary>
public class UserSeekingGender
{
    public Guid UserId { get; set; }
    public int GenderId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Bảng user_interests: sở thích của người dùng, là các tag loại interest.</summary>
public class UserInterest
{
    public Guid UserId { get; set; }
    public int TagId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Bảng consents: mỗi lần đồng ý điều khoản và chính sách dữ liệu, kèm phiên bản chính sách (BR-ACC-02).
/// Rút lại đồng ý thì ghi revoked_at, không xóa dòng.
/// </summary>
public class Consent : Entity
{
    public Guid UserId { get; set; }
    public required string PolicyVersion { get; set; }
    public DateTime? RevokedAt { get; set; }
}

/// <summary>BR-ACC-19: loại định danh bị chặn đăng ký lại.</summary>
public enum BannedIdentifierType
{
    Email,
    Phone,
}

/// <summary>
/// Bảng banned_identifiers (BR-ACC-19): bản băm có khóa bí mật (HMAC-SHA256) của email, số điện thoại của tài khoản đang bị
/// ban vĩnh viễn đã tự xóa, để chặn đăng ký lại. Không lưu dữ liệu gốc, không khóa ngoại.
/// </summary>
public class BannedIdentifier
{
    public long Id { get; set; }
    public BannedIdentifierType Type { get; set; }

    /// <summary>HMAC-SHA256 dạng hex chữ thường (64 ký tự).</summary>
    public required string ValueHash { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
