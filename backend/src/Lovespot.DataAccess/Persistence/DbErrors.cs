using Npgsql;

namespace Lovespot.DataAccess.Persistence;

/// <summary>Đọc lỗi của PostgreSQL để lớp Business đổi thành lỗi nghiệp vụ mà không cần biết Npgsql.</summary>
public static class DbErrors
{
    /// <summary>Tên ràng buộc unique bị vi phạm (mã 23505), hoặc null nếu không phải lỗi này.</summary>
    public static string? UniqueViolation(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
            {
                return pg.ConstraintName;
            }
        }

        return null;
    }
}
