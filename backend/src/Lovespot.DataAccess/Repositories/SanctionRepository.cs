using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Truy cập user_sanctions.</summary>
public interface ISanctionRepository
{
    /// <summary>
    /// Xử phạt mới nhất thuộc các loại cho trước, chưa gỡ, đã bắt đầu và chưa hết hạn tại <paramref name="at"/>
    /// (end_at trống là vĩnh viễn).
    /// </summary>
    Task<UserSanction?> GetLatestInEffectAsync(
        Guid userId, IReadOnlyCollection<SanctionType> types, DateTime at, CancellationToken ct);
}

public sealed class SanctionRepository(AppDbContext db) : ISanctionRepository
{
    public Task<UserSanction?> GetLatestInEffectAsync(
        Guid userId, IReadOnlyCollection<SanctionType> types, DateTime at, CancellationToken ct) =>
        db.UserSanctions.AsNoTracking()
            .Where(s => s.UserId == userId
                && types.Contains(s.Type)
                && s.LiftedAt == null
                && s.StartAt <= at
                && (s.EndAt == null || s.EndAt > at))
            .OrderByDescending(s => s.StartAt)
            .FirstOrDefaultAsync(ct);
}
