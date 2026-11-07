using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Truy cập bảng users. Chỉ đọc ghi; quy tắc nghiệp vụ ở lớp Business.</summary>
public interface IUserRepository
{
    /// <summary>Tài khoản chưa xóa ứng với claim "sub", không theo dõi thay đổi.</summary>
    Task<User?> FindBySubjectAsync(string cognitoSub, CancellationToken ct);
}

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> FindBySubjectAsync(string cognitoSub, CancellationToken ct) =>
        db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.CognitoSub == cognitoSub, ct);
}
