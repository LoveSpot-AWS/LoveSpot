using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>
/// Truy cập bảng places. Repository chỉ đọc ghi dữ liệu, không chứa quy tắc nghiệp vụ:
/// lọc "chỉ địa điểm active cho Guest" là quyết định của lớp Business, truyền xuống bằng tham số.
/// </summary>
public interface IPlaceRepository
{
    /// <summary>Trả về tối đa <paramref name="take"/> dòng, kèm Category, sắp theo tên.</summary>
    Task<IReadOnlyList<Place>> SearchAsync(
        PlaceStatus status, int? categoryId, string? keyword, int skip, int take, CancellationToken ct);

    Task<Place?> GetByIdAsync(Guid id, CancellationToken ct);

    void Add(Place place);
}

public sealed class PlaceRepository(AppDbContext db) : IPlaceRepository
{
    public async Task<IReadOnlyList<Place>> SearchAsync(
        PlaceStatus status, int? categoryId, string? keyword, int skip, int take, CancellationToken ct)
    {
        var query = db.Places.AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.Status == status);

        if (categoryId is { } id)
        {
            query = query.Where(p => p.CategoryId == id);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var q = keyword.Trim().ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(q) || p.Address.ToLower().Contains(q));
        }

        return await query
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);
    }

    public Task<Place?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Places.AsNoTracking()
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

    public void Add(Place place) => db.Places.Add(place);
}
