namespace Lovespot.Business.Common;

/// <summary>
/// Lỗi nghiệp vụ. Code là mã ổn định để FE xử lý, dạng MODULE_LY_DO, ví dụ BKG_SHOP_NOT_APPROVED.
/// Lớp API đổi thành ProblemDetails (RFC 9457).
/// </summary>
public class AppException(string code, string message, int statusCode = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}

public sealed class NotFoundException(string code, string message) : AppException(code, message, 404)
{
}

public sealed class ForbiddenException(string code, string message) : AppException(code, message, 403)
{
}

public sealed class ConflictException(string code, string message) : AppException(code, message, 409)
{
}

/// <summary>
/// Kết quả phân trang theo số trang, dùng cho danh mục như địa điểm.
/// Bảng tin, tin nhắn, thông báo sẽ dùng phân trang theo con trỏ (tài liệu kiến trúc, mục 4).
/// </summary>
public sealed record PageResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, bool HasMore);

/// <summary>
/// Vai trò dạng chuỗi dùng ở lớp API (claim trong JWT). Lớp API không dùng enum của Data Access.
/// </summary>
public static class Roles
{
    public const string Member = "member";
    public const string Shop = "shop";
    public const string Staff = "staff";
    public const string Admin = "admin";

    public static readonly IReadOnlyList<string> All = [Member, Shop, Staff, Admin];
}

/// <summary>Người đang gọi API. Lớp API cài đặt từ JWT; việc định kỳ không có người dùng.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>Một giá trị trong <see cref="Roles"/>, hoặc null khi là Guest.</summary>
    string? Role { get; }
}
