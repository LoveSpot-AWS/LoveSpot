using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Bộ lọc địa điểm ứng viên gửi cho AI. Tag: có ít nhất một tag đã chọn.</summary>
public sealed record AiCandidateFilter(
    PlaceStatus Status,
    decimal? MinLat,
    decimal? MaxLat,
    decimal? MinLng,
    decimal? MaxLng,
    int? BudgetMax,
    IReadOnlyCollection<int> CategoryIds,
    IReadOnlyCollection<int> TagIds);

/// <summary>Địa điểm kèm tên danh mục và tên các tag.</summary>
public sealed record PlaceWithTags(Place Place, string CategoryName, IReadOnlyList<string> Tags);

/// <summary>Truy cập ai_requests, date_plans, plan_items. ai_requests không bật nhật ký (BR-ADM-09).</summary>
public interface IAiPlansRepository
{
    // ---------- Lần gọi AI ----------

    void AddRequest(AiRequest request);

    /// <summary>Số lần gọi đã có kết quả (response khác null) của người dùng từ <paramref name="since"/> (BR-AI-02, BR-AI-15).</summary>
    Task<int> CountAnsweredSinceAsync(Guid userId, DateTime since, CancellationToken ct);

    Task<AiRequest?> GetRequestAsync(Guid id, CancellationToken ct);

    /// <summary>Tối đa <paramref name="take"/> địa điểm ứng viên, mới cập nhật trước.</summary>
    Task<IReadOnlyList<PlaceWithTags>> GetCandidatesAsync(AiCandidateFilter filter, int take, CancellationToken ct);

    /// <summary>Địa điểm kèm danh mục và tag, kể cả đã xóa mềm (để plan cũ vẫn hiện).</summary>
    Task<IReadOnlyDictionary<Guid, PlaceWithTags>> GetPlacesAsync(IReadOnlyCollection<Guid> placeIds, CancellationToken ct);

    // ---------- Plan ----------

    void AddPlan(DatePlan plan);

    void RemovePlan(DatePlan plan);

    Task<DatePlan?> GetPlanAsync(Guid id, CancellationToken ct);

    Task<DatePlan?> GetPlanForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Plan cá nhân của người dùng (couple_id trống, khi <paramref name="personal"/>) và plan thuộc các Couple trong
    /// <paramref name="coupleIds"/>; mới nhất trước.
    /// </summary>
    Task<IReadOnlyList<DatePlan>> ListPlansAsync(
        Guid userId, bool personal, IReadOnlyCollection<Guid> coupleIds, int skip, int take, CancellationToken ct);

    /// <summary>Plan đã chia sẻ do người dùng tạo, mới nhất trước.</summary>
    Task<IReadOnlyList<DatePlan>> ListSharedPlansAsync(Guid creatorId, int skip, int take, CancellationToken ct);

    // ---------- Chặng ----------

    Task<IReadOnlyList<PlanItem>> GetItemsAsync(IReadOnlyCollection<Guid> planIds, CancellationToken ct);

    Task<IReadOnlyList<PlanItem>> GetItemsForUpdateAsync(Guid planId, CancellationToken ct);

    void AddItem(PlanItem item);

    void RemoveItem(PlanItem item);
}

public sealed class AiPlansRepository(AppDbContext db) : IAiPlansRepository
{
    public void AddRequest(AiRequest request) => db.AiRequests.Add(request);

    public Task<int> CountAnsweredSinceAsync(Guid userId, DateTime since, CancellationToken ct) =>
        db.AiRequests.CountAsync(r => r.UserId == userId && r.CreatedAt >= since && r.Response != null, ct);

    public Task<AiRequest?> GetRequestAsync(Guid id, CancellationToken ct) =>
        db.AiRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<PlaceWithTags>> GetCandidatesAsync(AiCandidateFilter f, int take, CancellationToken ct)
    {
        var query = db.Places.AsNoTracking().Where(p => p.Status == f.Status);
        if (f.MinLat is { } minLat) query = query.Where(p => p.Lat >= minLat);
        if (f.MaxLat is { } maxLat) query = query.Where(p => p.Lat <= maxLat);
        if (f.MinLng is { } minLng) query = query.Where(p => p.Lng >= minLng);
        if (f.MaxLng is { } maxLng) query = query.Where(p => p.Lng <= maxLng);
        if (f.BudgetMax is { } budget) query = query.Where(p => p.PriceMin != null && p.PriceMin <= budget);
        if (f.CategoryIds.Count > 0) query = query.Where(p => f.CategoryIds.Contains(p.CategoryId));
        if (f.TagIds.Count > 0)
        {
            query = query.Where(p => db.PlaceTags.Any(pt => pt.PlaceId == p.Id && f.TagIds.Contains(pt.TagId)));
        }

        var places = await query.OrderByDescending(p => p.UpdatedAt ?? p.CreatedAt).ThenBy(p => p.Id).Take(take).ToListAsync(ct);
        return await WithTagsAsync(places, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, PlaceWithTags>> GetPlacesAsync(
        IReadOnlyCollection<Guid> placeIds, CancellationToken ct)
    {
        var places = await db.Places.IgnoreQueryFilters().AsNoTracking().Where(p => placeIds.Contains(p.Id)).ToListAsync(ct);
        return (await WithTagsAsync(places, ct)).ToDictionary(p => p.Place.Id);
    }

    public void AddPlan(DatePlan plan) => db.DatePlans.Add(plan);

    public void RemovePlan(DatePlan plan) => db.DatePlans.Remove(plan);

    public Task<DatePlan?> GetPlanAsync(Guid id, CancellationToken ct) =>
        db.DatePlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<DatePlan?> GetPlanForUpdateAsync(Guid id, CancellationToken ct) =>
        db.DatePlans.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<DatePlan>> ListPlansAsync(
        Guid userId, bool personal, IReadOnlyCollection<Guid> coupleIds, int skip, int take, CancellationToken ct) =>
        await db.DatePlans.AsNoTracking()
            .Where(p => (personal && p.CoupleId == null && p.CreatedBy == userId)
                || (p.CoupleId != null && coupleIds.Contains(p.CoupleId.Value)))
            .OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<DatePlan>> ListSharedPlansAsync(Guid creatorId, int skip, int take, CancellationToken ct) =>
        await db.DatePlans.AsNoTracking()
            .Where(p => p.CreatedBy == creatorId && p.IsShared)
            .OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PlanItem>> GetItemsAsync(IReadOnlyCollection<Guid> planIds, CancellationToken ct) =>
        await db.PlanItems.AsNoTracking()
            .Where(i => planIds.Contains(i.PlanId))
            .OrderBy(i => i.PlanId).ThenBy(i => i.SortOrder)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PlanItem>> GetItemsForUpdateAsync(Guid planId, CancellationToken ct) =>
        await db.PlanItems.Where(i => i.PlanId == planId).OrderBy(i => i.SortOrder).ToListAsync(ct);

    public void AddItem(PlanItem item) => db.PlanItems.Add(item);

    public void RemoveItem(PlanItem item) => db.PlanItems.Remove(item);

    private async Task<IReadOnlyList<PlaceWithTags>> WithTagsAsync(IReadOnlyList<Place> places, CancellationToken ct)
    {
        var ids = places.Select(p => p.Id).ToList();
        var categoryIds = places.Select(p => p.CategoryId).Distinct().ToList();
        var categories = await db.Categories.AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var tags = (await db.PlaceTags.AsNoTracking()
                .Where(pt => ids.Contains(pt.PlaceId))
                .Join(db.Tags, pt => pt.TagId, t => t.Id, (pt, t) => new { pt.PlaceId, t.Name })
                .ToListAsync(ct))
            .GroupBy(x => x.PlaceId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.Name).OrderBy(n => n).ToList());

        return places.Select(p => new PlaceWithTags(
            p, categories.GetValueOrDefault(p.CategoryId, string.Empty), tags.GetValueOrDefault(p.Id) ?? [])).ToList();
    }
}
