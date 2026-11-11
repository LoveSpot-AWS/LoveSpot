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

    /// <summary>
    /// Chờ tới khi giữ được khóa rồi chạy việc trong transaction, lưu và commit. Dùng để hai request tác động
    /// lên cùng một đối tượng chạy lần lượt (ví dụ hai người thích nhau cùng lúc). Lỗi trong việc thì rollback.
    /// </summary>
    Task RunAsync(long lockKey, Func<CancellationToken, Task> work, CancellationToken ct);

    /// <summary>
    /// Giữ thêm một khóa trong transaction đang chạy (bên trong RunAsync hoặc TryRunAsync); nhả khi transaction kết thúc.
    /// Nhiều khóa thì luôn lấy theo cùng một thứ tự để không deadlock.
    /// </summary>
    /// <summary>
    /// Như <see cref="RunAsync"/> nhưng cuối cùng hủy transaction thay vì commit: dùng cho chạy thử (dry-run) để mọi bước, kể cả
    /// ràng buộc của cơ sở dữ liệu, chạy y như thật mà không ghi gì.
    /// </summary>
    Task RunAndRollbackAsync(long lockKey, Func<CancellationToken, Task> work, CancellationToken ct);

    Task LockAsync(long lockKey, CancellationToken ct);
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

    public async Task LockAsync(long lockKey, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("LockAsync chỉ dùng bên trong một transaction.");
        }

        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({lockKey})", ct);
    }

    public async Task RunAndRollbackAsync(long lockKey, Func<CancellationToken, Task> work, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({lockKey})", ct);

        await work(ct);
        await db.SaveChangesAsync(ct);
        await tx.RollbackAsync(ct);
        db.ChangeTracker.Clear();
    }

    public async Task RunAsync(long lockKey, Func<CancellationToken, Task> work, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({lockKey})", ct);

        await work(ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
