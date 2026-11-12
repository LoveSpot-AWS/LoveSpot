using FluentValidation;

namespace Lovespot.Business.Common;

/// <summary>
/// Lỗi nghiệp vụ. Code là mã ổn định để FE xử lý, dạng MODULE_LY_DO, ví dụ BKG_SHOP_NOT_APPROVED.
/// Lớp API đổi thành ProblemDetails (RFC 9457).
/// </summary>
public class AppException(
    string code,
    string message,
    int statusCode = 400,
    IReadOnlyDictionary<string, object?>? details = null) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;

    /// <summary>Dữ liệu thêm cho FE (ví dụ số đơn sắp tới), đưa vào ProblemDetails cạnh "code".</summary>
    public IReadOnlyDictionary<string, object?>? Details { get; } = details;
}

public sealed class NotFoundException(string code, string message) : AppException(code, message, 404)
{
}

public sealed class ForbiddenException(string code, string message) : AppException(code, message, 403)
{
}

public sealed class ConflictException(string code, string message, IReadOnlyDictionary<string, object?>? details = null)
    : AppException(code, message, 409, details)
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

/// <summary>Trạng thái tài khoản dạng chuỗi (BR-ACC-04), dùng ở lớp API giống <see cref="Roles"/>.</summary>
public static class AccountStatuses
{
    public const string Active = "active";
    public const string Deactivated = "deactivated";
    public const string Suspended = "suspended";
    public const string Banned = "banned";
}

/// <summary>
/// Người đang gọi API, đã tra trong bảng users. Lớp API cài đặt; việc định kỳ không có người dùng.
/// Vai trò và trạng thái luôn đọc từ cơ sở dữ liệu, không đọc từ token.
/// </summary>
public interface ICurrentUser
{
    /// <summary>Null khi là Guest, hoặc khi đã đăng nhập nhưng chưa hoàn tất hồ sơ (chưa có dòng users).</summary>
    Guid? UserId { get; }

    /// <summary>Một giá trị trong <see cref="Roles"/>, hoặc null khi chưa có dòng users.</summary>
    string? Role { get; }

    /// <summary>Một giá trị trong <see cref="AccountStatuses"/>, hoặc null khi chưa có dòng users.</summary>
    string? Status { get; }
}

/// <summary>
/// Máy gọi API. Lớp API cài đặt: IP đã qua ForwardedHeaders, chỉ tin X-Forwarded-For từ proxy đã khai báo.
/// </summary>
public interface IRequestClient
{
    /// <summary>Null khi không xác định được (không phải request HTTP).</summary>
    System.Net.IPAddress? IpAddress { get; }
}

/// <summary>Danh tính do nhà cung cấp đăng nhập xác nhận (Cognito, hoặc token dev ở môi trường Development).</summary>
public sealed record ExternalIdentity(string Subject, string? Email, bool EmailVerified);

/// <summary>
/// Đọc danh tính đăng nhập của request hiện tại. Lớp API cài đặt: hiện đọc claim sub, email, email_verified
/// trong token. Nếu sau này dùng access token của Cognito (không có email) thì thay bản cài đặt
/// bằng bản gọi /oauth2/userInfo, lớp Business không đổi.
/// </summary>
public interface IExternalIdentityProvider
{
    /// <summary>Null khi request không có token hợp lệ.</summary>
    Task<ExternalIdentity?> GetAsync(CancellationToken ct);
}

/// <summary>Tài khoản ứng với một danh tính đăng nhập: id, vai trò, trạng thái đọc từ bảng users.</summary>
/// <param name="ConsentRequired">Member, Shop chưa đồng ý phiên bản chính sách hiện hành (BR-ADM-15, BR-ACC-02).</param>
public sealed record AccountContext(Guid UserId, string Role, string Status, bool ConsentRequired);

/// <summary>Lớp API gọi ở mỗi request đã xác thực để biết người gọi là ai trong Lovespot.</summary>
public interface IAccountContextResolver
{
    /// <summary>Null khi chưa có dòng users cho danh tính này (chưa hoàn tất hồ sơ, hoặc đã xóa).</summary>
    Task<AccountContext?> FindAsync(string subject, CancellationToken ct);
}

/// <summary>Tham số phân trang theo số trang (query string ?page=&amp;pageSize=).</summary>
public sealed record PageQuery(int Page = 1, int PageSize = 20)
{
    public int Skip => (Page - 1) * PageSize;

    /// <summary>Lấy dư một dòng để biết còn trang sau mà không cần COUNT(*).</summary>
    public int Take => PageSize + 1;

    public PageResult<TOut> ToResult<TIn, TOut>(IReadOnlyList<TIn> rows, Func<TIn, TOut> map) =>
        new(rows.Take(PageSize).Select(map).ToList(), Page, PageSize, rows.Count > PageSize);
}

public sealed class PageQueryValidator : AbstractValidator<PageQuery>
{
    public PageQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}

/// <summary>
/// Kết quả phân trang theo con trỏ (tài liệu kiến trúc, mục 4): bảng tin, tin nhắn, thông báo.
/// NextCursor null khi đã hết.
/// </summary>
public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>Con trỏ trỏ tới dòng cuối của trang trước, mã hóa (created_at, id) thành chuỗi base64url.</summary>
public static class Cursor
{
    public static string Encode(DateTime createdAt, Guid id) =>
        Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes($"{createdAt.Ticks}:{id:N}"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool TryDecode(string? cursor, out DateTime createdAt, out Guid id)
    {
        createdAt = default;
        id = default;
        if (string.IsNullOrEmpty(cursor) || cursor.Length > 100)
        {
            return false;
        }

        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
            var parts = System.Text.Encoding.ASCII.GetString(Convert.FromBase64String(base64)).Split(':');
            if (parts.Length == 2
                && long.TryParse(parts[0], out var ticks)
                && ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks
                && Guid.TryParseExact(parts[1], "N", out id))
            {
                createdAt = new DateTime(ticks, DateTimeKind.Utc);
                return true;
            }
        }
        catch (FormatException)
        {
        }

        id = default;
        return false;
    }
}

/// <summary>
/// Chức năng của web người dùng chỉ dành cho Member và Shop; Staff, Admin dùng web quản trị (tài liệu kiến trúc, mục 5).
/// </summary>
public static class UserFeatureGuard
{
    /// <returns>Id người gọi.</returns>
    /// <exception cref="ForbiddenException">Người gọi không phải Member hay Shop, với mã <paramref name="code"/>.</exception>
    public static Guid RequireMemberOrShop(ICurrentUser currentUser, string code = "ACC_ROLE_NOT_ALLOWED") =>
        currentUser.Role is Roles.Member or Roles.Shop && currentUser.UserId is { } id
            ? id
            : throw new ForbiddenException(code, "Chức năng chỉ dành cho Member và Shop.");
}
