using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Đọc ghi tham số vận hành trong system_settings (BR-ADM-12).</summary>
public interface ISystemSettingRepository
{
    /// <summary>Giá trị JSON thô của tham số, hoặc null khi chưa có.</summary>
    Task<string?> GetValueAsync(string key, CancellationToken ct);

    /// <summary>Mọi tham số, sắp theo key.</summary>
    Task<IReadOnlyList<SystemSetting>> ListAsync(CancellationToken ct);

    /// <summary>Có theo dõi thay đổi để sửa.</summary>
    Task<SystemSetting?> GetForUpdateAsync(string key, CancellationToken ct);

    void Add(SystemSetting setting);
}

public sealed class SystemSettingRepository(AppDbContext db) : ISystemSettingRepository
{
    public Task<string?> GetValueAsync(string key, CancellationToken ct) =>
        db.SystemSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<SystemSetting>> ListAsync(CancellationToken ct) =>
        await db.SystemSettings.AsNoTracking().OrderBy(s => s.Key).ToListAsync(ct);

    public Task<SystemSetting?> GetForUpdateAsync(string key, CancellationToken ct) =>
        db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct);

    public void Add(SystemSetting setting) => db.SystemSettings.Add(setting);
}
