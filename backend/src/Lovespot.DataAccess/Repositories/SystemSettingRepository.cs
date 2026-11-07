using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Đọc tham số vận hành trong system_settings (BR-ADM-12).</summary>
public interface ISystemSettingRepository
{
    /// <summary>Giá trị JSON thô của tham số, hoặc null khi chưa có.</summary>
    Task<string?> GetValueAsync(string key, CancellationToken ct);
}

public sealed class SystemSettingRepository(AppDbContext db) : ISystemSettingRepository
{
    public Task<string?> GetValueAsync(string key, CancellationToken ct) =>
        db.SystemSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(ct);
}
