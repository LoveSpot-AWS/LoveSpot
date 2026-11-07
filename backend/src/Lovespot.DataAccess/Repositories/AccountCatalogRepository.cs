using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Danh mục dùng khi khai hồ sơ: genders và tags loại interest.</summary>
public interface IAccountCatalogRepository
{
    Task<IReadOnlyList<Gender>> GetGendersAsync(CancellationToken ct);

    Task<IReadOnlyList<Tag>> GetInterestTagsAsync(CancellationToken ct);

    /// <summary>Số id trong danh sách có trong bảng genders.</summary>
    Task<int> CountGendersAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    /// <summary>Số id trong danh sách là tag loại interest.</summary>
    Task<int> CountInterestTagsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);
}

public sealed class AccountCatalogRepository(AppDbContext db) : IAccountCatalogRepository
{
    public async Task<IReadOnlyList<Gender>> GetGendersAsync(CancellationToken ct) =>
        await db.Genders.AsNoTracking().OrderBy(g => g.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<Tag>> GetInterestTagsAsync(CancellationToken ct) =>
        await db.Tags.AsNoTracking().Where(t => t.Type == TagType.Interest).OrderBy(t => t.Name).ToListAsync(ct);

    public Task<int> CountGendersAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        db.Genders.CountAsync(g => ids.Contains(g.Id), ct);

    public Task<int> CountInterestTagsAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        db.Tags.CountAsync(t => t.Type == TagType.Interest && ids.Contains(t.Id), ct);
}
