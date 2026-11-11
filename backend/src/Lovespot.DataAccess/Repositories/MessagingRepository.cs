using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>
/// Truy cập conversations, messages. Bảng messages không bật nhật ký (BR-ADM-09) và dùng xóa mềm:
/// hàm đọc tin để hiển thị lấy cả tin đã xóa để giữ đúng vị trí (BR-MSG-12).
/// </summary>
public interface IMessagingRepository
{
    Task<Conversation?> GetConversationAsync(Guid id, CancellationToken ct);

    Task<Conversation?> GetConversationForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Cuộc trò chuyện direct của hai người, không phân biệt thứ tự.</summary>
    Task<Conversation?> FindDirectAsync(Guid a, Guid b, CancellationToken ct);

    Task<Conversation?> FindShopAsync(Guid customerId, Guid shopId, CancellationToken ct);

    void AddConversation(Conversation conversation);

    /// <summary>
    /// Cuộc trò chuyện đã có tin của một người dùng (direct, và shop với vai khách), mới nhất trước, sau con trỏ
    /// (last_message_at, id). Bỏ cuộc trò chuyện mà bên kia (người dùng, hoặc chủ quán) có trạng thái
    /// <paramref name="hiddenStatus"/> hoặc đã xóa.
    /// </summary>
    Task<IReadOnlyList<Conversation>> ListForUserAsync(
        Guid userId, UserStatus hiddenStatus, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct);

    /// <summary>Cuộc trò chuyện đã có tin của một Shop; bỏ khách có trạng thái <paramref name="hiddenStatus"/> hoặc đã xóa.</summary>
    Task<IReadOnlyList<Conversation>> ListForShopAsync(
        Guid shopId, UserStatus hiddenStatus, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct);

    /// <summary>
    /// Tổng tin chưa đọc, chưa xóa mà người khác gửi tới <paramref name="readerId"/>, và số cuộc trò chuyện có tin chưa đọc,
    /// trong đúng các cuộc trò chuyện mà danh sách hiện ra (cùng điều kiện với ListForUserAsync, ListForShopAsync).
    /// </summary>
    /// <param name="shopId">Có khi người đọc là Shop: tính cuộc trò chuyện của quán; không có thì tính như Member.</param>
    Task<(int Messages, int Conversations)> CountUnreadTotalAsync(
        Guid readerId, Guid? shopId, UserStatus hiddenStatus, CancellationToken ct);

    void AddMessage(Message message);

    /// <summary>Tin chưa xóa, có theo dõi thay đổi.</summary>
    Task<Message?> GetMessageForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Tin của cuộc trò chuyện, kể cả tin đã xóa, mới nhất trước, sau con trỏ (created_at, id).</summary>
    Task<IReadOnlyList<Message>> ListMessagesAsync(
        Guid conversationId, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct);

    /// <summary>Tin cuối (kể cả tin đã xóa) của từng cuộc trò chuyện.</summary>
    Task<IReadOnlyDictionary<Guid, Message>> GetLastMessagesAsync(IReadOnlyCollection<Guid> conversationIds, CancellationToken ct);

    /// <summary>Số tin chưa đọc, chưa xóa mà người khác gửi tới <paramref name="readerId"/>, theo cuộc trò chuyện.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountUnreadAsync(
        IReadOnlyCollection<Guid> conversationIds, Guid readerId, CancellationToken ct);

    /// <summary>Những cuộc trò chuyện mà khách (user1_id) đã từng gửi tin, kể cả tin đã xóa.</summary>
    Task<HashSet<Guid>> GetConversationsWithCustomerMessageAsync(
        IReadOnlyCollection<Guid> conversationIds, CancellationToken ct);

    /// <summary>
    /// Một tin (kể cả đã xóa) kèm tối đa <paramref name="around"/> tin trước và <paramref name="around"/> tin sau trong cùng cuộc
    /// trò chuyện, theo thứ tự thời gian (BR-MSG-07).
    /// </summary>
    Task<IReadOnlyList<Message>> GetMessageWithContextAsync(Guid messageId, int around, CancellationToken ct);

    Task<Message?> GetMessageAsync(Guid id, CancellationToken ct);

    /// <summary>Đánh dấu đã đọc tin người khác gửi trong cuộc trò chuyện; chạy ngay một câu UPDATE.</summary>
    Task<int> MarkReadAsync(Guid conversationId, Guid readerId, DateTime readAt, CancellationToken ct);
}

public sealed class MessagingRepository(AppDbContext db) : IMessagingRepository
{
    public Task<Conversation?> GetConversationAsync(Guid id, CancellationToken ct) =>
        db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Conversation?> GetConversationForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Conversations.FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Conversation?> FindDirectAsync(Guid a, Guid b, CancellationToken ct) =>
        db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Type == ConversationType.Direct
            && ((c.User1Id == a && c.User2Id == b) || (c.User1Id == b && c.User2Id == a)), ct);

    public Task<Conversation?> FindShopAsync(Guid customerId, Guid shopId, CancellationToken ct) =>
        db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Type == ConversationType.Shop
            && c.User1Id == customerId && c.ShopId == shopId, ct);

    public void AddConversation(Conversation conversation) => db.Conversations.Add(conversation);

    public async Task<IReadOnlyList<Conversation>> ListForUserAsync(
        Guid userId, UserStatus hiddenStatus, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct) =>
        await Page(UserConversations(userId, hiddenStatus), beforeAt, beforeId, take, ct);

    public async Task<IReadOnlyList<Conversation>> ListForShopAsync(
        Guid shopId, UserStatus hiddenStatus, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct) =>
        await Page(ShopConversations(shopId, hiddenStatus), beforeAt, beforeId, take, ct);

    public async Task<(int Messages, int Conversations)> CountUnreadTotalAsync(
        Guid readerId, Guid? shopId, UserStatus hiddenStatus, CancellationToken ct)
    {
        var conversations = shopId is { } s ? ShopConversations(s, hiddenStatus) : UserConversations(readerId, hiddenStatus);
        var unread = db.Messages.Where(m => m.SenderId != readerId && m.ReadAt == null
            && conversations.Any(c => c.Id == m.ConversationId));
        var messages = await unread.CountAsync(ct);
        var withUnread = messages == 0 ? 0 : await unread.Select(m => m.ConversationId).Distinct().CountAsync(ct);
        return (messages, withUnread);
    }

    private IQueryable<Conversation> UserConversations(Guid userId, UserStatus hiddenStatus)
    {
        var visibleUsers = db.Users.Where(u => u.Status != hiddenStatus);
        return db.Conversations.AsNoTracking()
            .Where(c => c.LastMessageAt != null)
            .Where(c =>
                (c.Type == ConversationType.Direct
                    && (c.User1Id == userId || c.User2Id == userId)
                    && visibleUsers.Any(u => u.Id == (c.User1Id == userId ? c.User2Id : c.User1Id)))
                || (c.Type == ConversationType.Shop
                    && c.User1Id == userId
                    && db.Shops.Any(s => s.Id == c.ShopId && visibleUsers.Any(u => u.Id == s.OwnerUserId))));
    }

    private IQueryable<Conversation> ShopConversations(Guid shopId, UserStatus hiddenStatus) =>
        db.Conversations.AsNoTracking()
            .Where(c => c.Type == ConversationType.Shop && c.ShopId == shopId && c.LastMessageAt != null)
            .Where(c => db.Users.Any(u => u.Id == c.User1Id && u.Status != hiddenStatus));

    public void AddMessage(Message message) => db.Messages.Add(message);

    public Task<Message?> GetMessageForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Messages.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<Message>> ListMessagesAsync(
        Guid conversationId, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.Messages.IgnoreQueryFilters().AsNoTracking().Where(m => m.ConversationId == conversationId);
        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(m => EF.Functions.LessThan(ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(at, id)));
        }

        return await query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(take).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, Message>> GetLastMessagesAsync(
        IReadOnlyCollection<Guid> conversationIds, CancellationToken ct)
    {
        var rows = await db.Messages.IgnoreQueryFilters().AsNoTracking()
            .Where(m => conversationIds.Contains(m.ConversationId))
            .GroupBy(m => m.ConversationId)
            .Select(g => g.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).First())
            .ToListAsync(ct);
        return rows.ToDictionary(m => m.ConversationId);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountUnreadAsync(
        IReadOnlyCollection<Guid> conversationIds, Guid readerId, CancellationToken ct) =>
        await db.Messages.AsNoTracking()
            .Where(m => conversationIds.Contains(m.ConversationId) && m.SenderId != readerId && m.ReadAt == null)
            .GroupBy(m => m.ConversationId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    public async Task<HashSet<Guid>> GetConversationsWithCustomerMessageAsync(
        IReadOnlyCollection<Guid> conversationIds, CancellationToken ct) =>
        (await db.Conversations.AsNoTracking()
            .Where(c => conversationIds.Contains(c.Id)
                && db.Messages.IgnoreQueryFilters().Any(m => m.ConversationId == c.Id && m.SenderId == c.User1Id))
            .Select(c => c.Id)
            .ToListAsync(ct)).ToHashSet();

    public async Task<IReadOnlyList<Message>> GetMessageWithContextAsync(Guid messageId, int around, CancellationToken ct)
    {
        var all = db.Messages.IgnoreQueryFilters().AsNoTracking();
        var target = await all.FirstOrDefaultAsync(m => m.Id == messageId, ct);
        if (target is null)
        {
            return [];
        }

        var (at, id) = (target.CreatedAt, target.Id);
        var before = await all.Where(m => m.ConversationId == target.ConversationId
                && EF.Functions.LessThan(ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(at, id)))
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(around).ToListAsync(ct);
        var after = await all.Where(m => m.ConversationId == target.ConversationId
                && EF.Functions.GreaterThan(ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(at, id)))
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Take(around).ToListAsync(ct);
        return [.. before.AsEnumerable().Reverse(), target, .. after];
    }

    public Task<Message?> GetMessageAsync(Guid id, CancellationToken ct) =>
        db.Messages.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);

    public Task<int> MarkReadAsync(Guid conversationId, Guid readerId, DateTime readAt, CancellationToken ct) =>
        db.Messages
            .Where(m => m.ConversationId == conversationId && m.SenderId != readerId && m.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ReadAt, readAt), ct);

    private static async Task<IReadOnlyList<Conversation>> Page(
        IQueryable<Conversation> query, DateTime? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(c => EF.Functions.LessThan(
                ValueTuple.Create(c.LastMessageAt!.Value, c.Id), ValueTuple.Create(at, id)));
        }

        return await query.OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id).Take(take).ToListAsync(ct);
    }
}
