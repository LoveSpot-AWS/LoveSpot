using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Locking;

/// <summary>
/// Chạy một việc trong transaction, chỉ khi giữ được khóa advisory của PostgreSQL.
/// Dùng cho việc định kỳ: nhiều bản API cùng chạy thì chỉ một bản làm việc đó.
/// </summary>
public interface IExclusiveLock
{
    /// <returns>true nếu lấy được khóa và đã chạy xong việc; false nếu bản khác đang giữ khóa.</returns>
    Task<bool> TryRunAsync(long lockKey, Func<CancellationToken, Task> work, CancellationToken ct);
}

public sealed class PostgresExclusiveLock(AppDbContext db) : IExclusiveLock
{
    public async Task<bool> TryRunAsync(long lockKey, Func<CancellationToken, Task> work, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var gotLock = await db.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({lockKey}) AS \"Value\"")
            .SingleAsync(ct);

        if (!gotLock)
        {
            return false;
        }

        // Repository trong cùng scope dùng chung DbContext này, nên công việc chạy trong transaction trên.
        await work(ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
