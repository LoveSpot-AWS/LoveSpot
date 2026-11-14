using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>
/// Bộ lọc địa điểm ứng viên gửi cho AI. Tag: có ít nhất một tag đã chọn (đây là tập ứng viên cho AI chấm, khác bộ lọc
/// của người dùng ở BR-PLC-13). <paramref name="InterestNames"/>: tên sở thích (viết thường) dùng để xếp hạng.
/// </summary>
public sealed record AiCandidateFilter(
    PlaceStatus Status,
    decimal? MinLat,
    decimal? MaxLat,
    decimal? MinLng,
    decimal? MaxLng,
    int? BudgetMax,
    IReadOnlyCollection<int> CategoryIds,
    IReadOnlyCollection<int> TagIds,
    IReadOnlyCollection<string> InterestNames);

/// <summary>Một ứng viên kèm các tiêu chí xếp hạng (xem <see cref="CandidateRanking"/>).</summary>
public sealed class CandidateScore
{
    public required Place Place { get; init; }

    /// <summary>Số tag của quán trùng tag lọc hoặc trùng tên sở thích, cộng 1 nếu tên danh mục trùng sở thích.</summary>
    public int Matches { get; init; }

    /// <summary>Bình phương khoảng cách (độ) tới tâm khung bản đồ; 0 khi không có khung.</summary>
    public decimal Distance { get; init; }

    public DateTime Freshness { get; init; }
}

/// <summary>
/// Thứ tự chọn ứng viên cho AI: nhiều tag trùng (tag lọc, sở thích của người dùng và người kia nếu là Couple) trước;
/// rồi gần tâm khung bản đồ trước; cuối cùng mới cập nhật trước. Dùng chung cho truy vấn SQL và cho test.
/// </summary>
public static class CandidateRanking
{
    public static IOrderedQueryable<CandidateScore> Order(IQueryable<CandidateScore> candidates) =>
        candidates
            .OrderByDescending(c => c.Matches)
            .ThenBy(c => c.Distance)
            .ThenByDescending(c => c.Freshness)
            .ThenBy(c => c.Place.Id);
}

/// <summary>Địa điểm kèm tên danh mục và tên các tag.</summary>
public sealed record PlaceWithTags(Place Place, string CategoryName, IReadOnlyList<string> Tags);

/// <summary>Truy cập ai_requests, date_plans, plan_items. ai_requests không bật nhật ký (BR-ADM-09).</summary>
public interface IAiPlansRepository
{
    // ---------- Lần gọi AI ----------

    void AddRequest(AiRequest request);

    /// <summary>
    /// Số lần gọi đã có kết quả (response khác null) của người dùng từ <paramref name="since"/> (BR-AI-02, BR-AI-15);
    /// không đếm trợ lý chat (BR-AI-22).
    /// </summary>
    Task<int> CountAnsweredSinceAsync(Guid userId, DateTime since, CancellationToken ct);

    /// <summary>Số lần gọi đã có kết quả của Guest (không đăng nhập) theo IP đã băm, từ <paramref name="since"/> (BR-AI-19).</summary>
    Task<int> CountGuestAnsweredSinceAsync(string clientIpHash, DateTime since, CancellationToken ct);

    /// <summary>Số tin trợ lý chat đã trả lời cho Guest theo IP đã băm, từ <paramref name="since"/> (BR-AI-22).</summary>
    Task<int> CountGuestChatsSinceAsync(string clientIpHash, DateTime since, CancellationToken ct);

    Task<AiRequest?> GetRequestAsync(Guid id, CancellationToken ct);

    /// <summary>Tối đa <paramref name="take"/> địa điểm ứng viên, theo thứ tự <see cref="CandidateRanking"/>.</summary>
    Task<IReadOnlyList<PlaceWithTags>> GetCandidatesAsync(AiCandidateFilter filter, int take, CancellationToken ct);

    /// <summary>Địa điểm kèm danh mục và tag, kể cả đã xóa mềm (để plan cũ vẫn hiện).</summary>
    Task<IReadOnlyDictionary<Guid, PlaceWithTags>> GetPlacesAsync(IReadOnlyCollection<Guid> placeIds, CancellationToken ct);

    // ---------- Trợ lý chat (BR-AI-20..23) ----------

    void AddChatConversation(AiChatConversation conversation);

    void AddChatMessage(AiChatMessage message);

    /// <summary>Cuộc trò chuyện chưa xóa, đang theo dõi để sửa.</summary>
    Task<AiChatConversation?> GetChatConversationForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Cuộc trò chuyện chưa xóa của người dùng, mới cập nhật trước.</summary>
    Task<IReadOnlyList<AiChatConversation>> ListChatConversationsAsync(Guid userId, int skip, int take, CancellationToken ct);

    /// <summary><paramref name="take"/> tin mới nhất của cuộc trò chuyện, trả theo thứ tự cũ đến mới.</summary>
    Task<IReadOnlyList<AiChatMessage>> GetLatestChatMessagesAsync(Guid conversationId, int take, CancellationToken ct);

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

    Task<PlanItem?> GetItemAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<PlanItem>> GetItemsForUpdateAsync(Guid planId, CancellationToken ct);

    void AddItem(PlanItem item);

    void RemoveItem(PlanItem item);
}

public sealed class AiPlansRepository(AppDbContext db) : IAiPlansRepository
{
    public void AddRequest(AiRequest request) => db.AiRequests.Add(request);

    // Lần gọi trợ lý chat không tính vào lượt (BR-AI-22).
    public Task<int> CountAnsweredSinceAsync(Guid userId, DateTime since, CancellationToken ct) =>
        db.AiRequests.CountAsync(
            r => r.UserId == userId && r.CreatedAt >= since && r.Response != null && r.Type != AiRequestType.Chat, ct);

    public Task<int> CountGuestAnsweredSinceAsync(string clientIpHash, DateTime since, CancellationToken ct) =>
        db.AiRequests.CountAsync(
            r => r.UserId == null && r.ClientIpHash == clientIpHash && r.CreatedAt >= since && r.Response != null
                 && r.Type != AiRequestType.Chat, ct);

    public Task<int> CountGuestChatsSinceAsync(string clientIpHash, DateTime since, CancellationToken ct) =>
        db.AiRequests.CountAsync(
            r => r.UserId == null && r.ClientIpHash == clientIpHash && r.CreatedAt >= since && r.Response != null
                 && r.Type == AiRequestType.Chat, ct);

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

        var interests = f.InterestNames;
        var tagIds = f.TagIds;
        decimal? centerLat = f.MinLat is { } a && f.MaxLat is { } b ? (a + b) / 2 : null;
        decimal? centerLng = f.MinLng is { } c && f.MaxLng is { } d ? (c + d) / 2 : null;
        var scored = query.Select(p => new CandidateScore
        {
            Place = p,
            Matches = db.PlaceTags
                    .Where(pt => pt.PlaceId == p.Id)
                    .Join(db.Tags, pt => pt.TagId, t => t.Id, (pt, t) => t)
                    .Count(t => tagIds.Contains(t.Id) || interests.Contains(t.Name.ToLower()))
                + (db.Categories.Any(cat => cat.Id == p.CategoryId && interests.Contains(cat.Name.ToLower())) ? 1 : 0),
            Distance = centerLat == null || centerLng == null
                ? 0
                : (p.Lat - centerLat.Value) * (p.Lat - centerLat.Value) + (p.Lng - centerLng.Value) * (p.Lng - centerLng.Value),
            Freshness = p.UpdatedAt ?? p.CreatedAt,
        });

        var places = await CandidateRanking.Order(scored).Take(take).Select(c => c.Place).ToListAsync(ct);
        return await WithTagsAsync(places, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, PlaceWithTags>> GetPlacesAsync(
        IReadOnlyCollection<Guid> placeIds, CancellationToken ct)
    {
        var places = await db.Places.IgnoreQueryFilters().AsNoTracking().Where(p => placeIds.Contains(p.Id)).ToListAsync(ct);
        return (await WithTagsAsync(places, ct)).ToDictionary(p => p.Place.Id);
    }

    public void AddChatConversation(AiChatConversation conversation) => db.AiChatConversations.Add(conversation);

    public void AddChatMessage(AiChatMessage message) => db.AiChatMessages.Add(message);

    public Task<AiChatConversation?> GetChatConversationForUpdateAsync(Guid id, CancellationToken ct) =>
        db.AiChatConversations.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<AiChatConversation>> ListChatConversationsAsync(
        Guid userId, int skip, int take, CancellationToken ct) =>
        await db.AiChatConversations.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAt ?? c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AiChatMessage>> GetLatestChatMessagesAsync(
        Guid conversationId, int take, CancellationToken ct)
    {
        var latest = await db.AiChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(take)
            .ToListAsync(ct);
        latest.Reverse();
        return latest;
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

    public Task<PlanItem?> GetItemAsync(Guid id, CancellationToken ct) =>
        db.PlanItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);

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
