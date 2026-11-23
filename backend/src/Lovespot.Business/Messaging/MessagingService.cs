using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Messaging;

public interface IMessagingService
{
    Task<CursorPage<ConversationDto>> ListConversationsAsync(ListConversationsQuery query, CancellationToken ct);
    Task<UnreadMessagesDto> CountUnreadAsync(CancellationToken ct);
    Task<ConversationDto> StartDirectAsync(StartDirectConversationRequest request, CancellationToken ct);
    Task<ConversationDto> StartWithShopAsync(StartShopConversationRequest request, CancellationToken ct);
    Task<ConversationDto> StartWithCustomerAsync(StartCustomerConversationRequest request, CancellationToken ct);
    Task<ConversationDto> GetConversationAsync(Guid id, CancellationToken ct);
    Task<CursorPage<MessageDto>> ListMessagesAsync(Guid conversationId, ListMessagesQuery query, CancellationToken ct);
    Task<MessageDto> SendAsync(Guid conversationId, SendMessageRequest request, CancellationToken ct);
    Task<MarkReadResultDto> MarkReadAsync(Guid conversationId, CancellationToken ct);
    Task DeleteMessageAsync(Guid messageId, CancellationToken ct);
}

/// <summary>
/// UC-MSG-01..04. Member nhắn với người dùng và với Shop; Shop nhắn với khách. Quyền gửi luôn kiểm tra ở server
/// (BR-MSG-05). Tài khoản phải active (lớp API chặn), nên tài khoản bị khóa không gửi được (BR-MSG-10).
/// </summary>
public sealed class MessagingService(
    ICurrentUser currentUser,
    IMessagingRepository messaging,
    IUserRepository users,
    IShopRepository shops,
    IBookingRepository bookings,
    IRelationshipRepository relationships,
    INotificationRepository notifications,
    INotifier notifier,
    IRealtimeOutbox realtime,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    Lovespot.Business.Places.MediaUrls urls,
    IValidator<ListConversationsQuery> listConversationsValidator,
    IValidator<ListMessagesQuery> listMessagesValidator,
    IValidator<StartDirectConversationRequest> startDirectValidator,
    IValidator<StartShopConversationRequest> startShopValidator,
    IValidator<StartCustomerConversationRequest> startCustomerValidator,
    IValidator<SendMessageRequest> sendValidator) : IMessagingService
{
    public const string NoRelationship = "no_relationship";
    public const string Blocked = "blocked";
    public const string ShopUnavailable = "shop_unavailable";
    public const string CustomerNotEligible = "customer_not_eligible";
    public const string CustomerUnavailable = "customer_unavailable";

    // ---------- Danh sách, mở cuộc trò chuyện ----------

    /// <summary>
    /// Member: cuộc trò chuyện với người dùng và với Shop. Shop: cuộc trò chuyện với khách của quán.
    /// Chỉ cuộc trò chuyện đã có tin. BR-ACC-07: bên kia tự khóa thì ẩn. BR-MAT-11: chặn nhau vẫn thấy lịch sử.
    /// </summary>
    public async Task<CursorPage<ConversationDto>> ListConversationsAsync(ListConversationsQuery query, CancellationToken ct)
    {
        await listConversationsValidator.ValidateAndThrowAsync(query, ct);
        var viewer = await GetViewerAsync(ct);
        var (beforeAt, beforeId) = DecodeCursor(query.Cursor);

        IReadOnlyList<Conversation> rows = viewer.IsShop
            ? viewer.Shop is null
                ? []
                : await messaging.ListForShopAsync(viewer.Shop.Id, UserStatus.Deactivated, beforeAt, beforeId, query.Limit + 1, ct)
            : await messaging.ListForUserAsync(viewer.UserId, UserStatus.Deactivated, beforeAt, beforeId, query.Limit + 1, ct);

        var page = rows.Take(query.Limit).ToList();
        var described = await DescribeAsync(viewer, page, ct);
        var items = page.Select(c => described.GetValueOrDefault(c.Id)).OfType<ConversationDto>().ToList();
        var next = rows.Count > query.Limit ? Cursor.Encode(page[^1].LastMessageAt!.Value, page[^1].Id) : null;
        return new CursorPage<ConversationDto>(items, next);
    }

    /// <summary>
    /// Số tin chưa đọc cho huy hiệu tin nhắn: tính trên đúng các cuộc trò chuyện mà danh sách hiện ra (bên kia tự khóa thì
    /// không tính, BR-ACC-07). Shop chưa có đơn đăng ký thì 0.
    /// </summary>
    public async Task<UnreadMessagesDto> CountUnreadAsync(CancellationToken ct)
    {
        var viewer = await GetViewerAsync(ct);
        if (viewer.IsShop && viewer.Shop is null)
        {
            return new UnreadMessagesDto(0, 0);
        }

        var (messages, conversations) = await messaging.CountUnreadTotalAsync(
            viewer.UserId, viewer.IsShop ? viewer.Shop!.Id : null, UserStatus.Deactivated, ct);
        return new UnreadMessagesDto(messages, conversations);
    }

    /// <summary>
    /// BR-MSG-01: mỗi cặp đúng một cuộc trò chuyện; đã có thì trả cái cũ (kể cả khi chỉ còn xem, BR-MSG-03).
    /// Tạo mới chỉ khi đang gửi được: có match active hoặc kết nối accepted (BR-MSG-02), không chặn nhau (BR-MAT-11).
    /// </summary>
    public async Task<ConversationDto> StartDirectAsync(StartDirectConversationRequest request, CancellationToken ct)
    {
        await startDirectValidator.ValidateAndThrowAsync(request, ct);
        var viewer = await GetViewerAsync(ct);
        RequireMember(viewer);
        if (request.UserId == viewer.UserId)
        {
            throw new AppException("MSG_CANNOT_MESSAGE_SELF", "Không nhắn tin được với chính mình.");
        }

        var target = await users.GetAsync(request.UserId, ct);
        if (target is null || target.Role != UserRole.Member || target.Status == UserStatus.Deactivated)
        {
            throw UserNotFound();
        }

        if (await messaging.FindDirectAsync(viewer.UserId, target.Id, ct) is { } existing)
        {
            return await DescribeOneAsync(viewer, existing, ct);
        }

        if (await relationships.IsBlockedEitherAsync(viewer.UserId, target.Id, ct))
        {
            throw CannotStart(Blocked);
        }

        var ids = new[] { target.Id };
        if ((await relationships.GetActiveMatchPartnerIdsAsync(viewer.UserId, ids, ct)).Count == 0
            && (await relationships.GetConnectedIdsAsync(viewer.UserId, ids, ct)).Count == 0)
        {
            throw CannotStart(NoRelationship);
        }

        var conversation = new Conversation
        {
            Type = ConversationType.Direct,
            User1Id = viewer.UserId,
            User2Id = target.Id,
            CreatedAt = Now,
        };
        return await CreateAsync(viewer, conversation, "ux_conversations_direct_pair",
            c => messaging.FindDirectAsync(viewer.UserId, target.Id, c), ct);
    }

    /// <summary>
    /// UC-MSG-02, BR-MSG-08: Member nhắn Shop đã duyệt, không cần đã đặt chỗ; mỗi khách một cuộc trò chuyện
    /// với mỗi Shop (BR-MSG-04). Shop không nhắn Shop khác.
    /// </summary>
    public async Task<ConversationDto> StartWithShopAsync(StartShopConversationRequest request, CancellationToken ct)
    {
        await startShopValidator.ValidateAndThrowAsync(request, ct);
        var viewer = await GetViewerAsync(ct);
        RequireMember(viewer);

        var cards = await shops.GetCardsAsync([request.ShopId], ct);
        if (!cards.TryGetValue(request.ShopId, out var card)
            || card.Status != ShopStatus.Approved
            || card.OwnerStatus == UserStatus.Deactivated)
        {
            throw new NotFoundException("MSG_SHOP_NOT_FOUND", "Không tìm thấy Shop.");
        }

        if (await messaging.FindShopAsync(viewer.UserId, card.ShopId, ct) is { } existing)
        {
            return await DescribeOneAsync(viewer, existing, ct);
        }

        if (await relationships.IsBlockedEitherAsync(viewer.UserId, card.OwnerUserId, ct))
        {
            throw CannotStart(Blocked);
        }

        if (card.OwnerStatus != UserStatus.Active)
        {
            throw CannotStart(ShopUnavailable);
        }

        var conversation = new Conversation
        {
            Type = ConversationType.Shop,
            User1Id = viewer.UserId,
            ShopId = card.ShopId,
            CreatedAt = Now,
        };
        return await CreateAsync(viewer, conversation, "ux_conversations_customer_shop",
            c => messaging.FindShopAsync(viewer.UserId, card.ShopId, c), ct);
    }

    /// <summary>
    /// UC-MSG-03, BR-MSG-09: Shop nhắn trước cho khách có đơn đặt chỗ với quán (mọi trạng thái, kể cả đã hủy).
    /// Khách đã nhắn trước thì cuộc trò chuyện đã có, trả cái cũ.
    /// </summary>
    public async Task<ConversationDto> StartWithCustomerAsync(StartCustomerConversationRequest request, CancellationToken ct)
    {
        await startCustomerValidator.ValidateAndThrowAsync(request, ct);
        var viewer = await GetViewerAsync(ct);
        if (!viewer.IsShop)
        {
            throw new ForbiddenException("MSG_SHOP_ONLY", "Chức năng chỉ dành cho tài khoản Shop.");
        }

        if (viewer.Shop is not { Status: ShopStatus.Approved } shop)
        {
            throw CannotStart(ShopUnavailable);
        }

        var customer = await users.GetAsync(request.UserId, ct);
        if (customer is null || customer.Role != UserRole.Member || customer.Status == UserStatus.Deactivated)
        {
            throw UserNotFound();
        }

        if (await messaging.FindShopAsync(customer.Id, shop.Id, ct) is { } existing)
        {
            return await DescribeOneAsync(viewer, existing, ct);
        }

        if (await relationships.IsBlockedEitherAsync(viewer.UserId, customer.Id, ct))
        {
            throw CannotStart(Blocked);
        }

        // BR-MSG-10: khách bị khóa thì không nhắn được.
        if (customer.Status != UserStatus.Active)
        {
            throw CannotStart(CustomerUnavailable);
        }

        if ((await bookings.GetCustomersWithBookingsAsync(shop.Id, [customer.Id], ct)).Count == 0)
        {
            throw CannotStart(CustomerNotEligible);
        }

        var conversation = new Conversation
        {
            Type = ConversationType.Shop,
            User1Id = customer.Id,
            ShopId = shop.Id,
            CreatedAt = Now,
        };
        return await CreateAsync(viewer, conversation, "ux_conversations_customer_shop",
            c => messaging.FindShopAsync(customer.Id, shop.Id, c), ct);
    }

    public async Task<ConversationDto> GetConversationAsync(Guid id, CancellationToken ct)
    {
        var viewer = await GetViewerAsync(ct);
        var conversation = await GetParticipatingAsync(viewer, id, ct);
        return await DescribeOneAsync(viewer, conversation, ct);
    }

    // ---------- Tin nhắn ----------

    /// <summary>Mới nhất trước; tin đã xóa vẫn có mặt với IsDeleted = true, không có nội dung (BR-MSG-12).</summary>
    public async Task<CursorPage<MessageDto>> ListMessagesAsync(
        Guid conversationId, ListMessagesQuery query, CancellationToken ct)
    {
        await listMessagesValidator.ValidateAndThrowAsync(query, ct);
        var viewer = await GetViewerAsync(ct);
        var conversation = await GetParticipatingAsync(viewer, conversationId, ct);
        var context = await LoadContextAsync(viewer, [conversation], ct);
        EnsureVisible(context, conversation);

        var (beforeAt, beforeId) = DecodeCursor(query.Cursor);
        var rows = await messaging.ListMessagesAsync(conversation.Id, beforeAt, beforeId, query.Limit + 1, ct);
        var items = rows.Take(query.Limit).Select(m => ToMessageDto(context, conversation, m)).ToList();
        var next = rows.Count > query.Limit ? Cursor.Encode(items[^1].CreatedAt, items[^1].Id) : null;
        return new CursorPage<MessageDto>(items, next);
    }

    /// <summary>
    /// BR-MSG-05: kiểm tra quyền gửi ở mỗi lần gửi. BR-MSG-13: chỉ chữ, 1–2000 ký tự sau khi bỏ khoảng trắng.
    /// BR-MSG-11: mỗi cuộc trò chuyện tối đa một thông báo "message" chưa đọc cho người nhận; từng tin vẫn được đẩy
    /// realtime. Gửi tin chạy dưới khóa của cuộc trò chuyện, nên hai tin gửi cùng lúc không tạo hai thông báo.
    /// </summary>
    public async Task<MessageDto> SendAsync(Guid conversationId, SendMessageRequest request, CancellationToken ct)
    {
        await sendValidator.ValidateAndThrowAsync(request, ct);
        var viewer = await GetViewerAsync(ct);
        await GetParticipatingAsync(viewer, conversationId, ct);

        MessageDto dto = null!;
        await locks.RunAsync(PairLock.Key("conversation", conversationId, conversationId), async c =>
        {
            var conversation = await messaging.GetConversationForUpdateAsync(conversationId, c) ?? throw ConversationNotFound();
            var context = await LoadContextAsync(viewer, [conversation], c);
            EnsureVisible(context, conversation);

            var (canSend, reason) = CanSend(context, conversation);
            if (!canSend)
            {
                throw new AppException(
                    "MSG_CANNOT_SEND", "Bạn không gửi được tin trong cuộc trò chuyện này.", 403,
                    new Dictionary<string, object?> { ["reason"] = reason });
            }

            var now = Now;
            var message = new Message
            {
                ConversationId = conversation.Id,
                SenderId = viewer.UserId,
                Content = request.Content!.Trim(),
                CreatedAt = now,
            };
            messaging.AddMessage(message);
            conversation.LastMessageAt = now;

            var recipientId = CounterpartUserId(context, conversation);
            if (!await notifications.HasUnreadAsync(
                    recipientId, NotificationType.Message, NotificationTargetType.Conversation, conversation.Id, c))
            {
                await notifier.NotifyAsync(
                    recipientId, viewer.UserId, NotificationType.Message, NotificationTargetType.Conversation,
                    conversation.Id, c);
            }

            dto = ToMessageDto(context, conversation, message);
            realtime.Enqueue(recipientId, RealtimeEvents.Message, dto);
            realtime.Enqueue(viewer.UserId, RealtimeEvents.Message, dto);
        }, ct);

        return dto;
    }

    /// <summary>
    /// UC-MSG-01: mở cuộc trò chuyện thì tin của bên kia thành đã đọc. BR-MSG-11: thông báo "message" của cuộc trò
    /// chuyện cũng thành đã đọc. Bên kia nhận sự kiện "conversation_read".
    /// </summary>
    public async Task<MarkReadResultDto> MarkReadAsync(Guid conversationId, CancellationToken ct)
    {
        var viewer = await GetViewerAsync(ct);
        var conversation = await GetParticipatingAsync(viewer, conversationId, ct);
        var context = await LoadContextAsync(viewer, [conversation], ct);
        EnsureVisible(context, conversation);

        var now = Now;
        var updated = await messaging.MarkReadAsync(conversation.Id, viewer.UserId, now, ct);
        await notifications.MarkReadByTargetAsync(
            viewer.UserId, NotificationType.Message, NotificationTargetType.Conversation, conversation.Id, now, ct);

        if (updated > 0)
        {
            realtime.Enqueue(
                CounterpartUserId(context, conversation), RealtimeEvents.ConversationRead,
                new ConversationReadDto(conversation.Id, viewer.UserId, now));
        }

        return new MarkReadResultDto(updated);
    }

    /// <summary>
    /// UC-MSG-04, BR-MSG-12: người gửi xóa tin của mình lúc nào cũng được; xóa mềm nên tin đã bị báo cáo vẫn còn
    /// làm bằng chứng (BR-MSG-06). Cả hai bên nhận sự kiện "message_deleted".
    /// </summary>
    public async Task DeleteMessageAsync(Guid messageId, CancellationToken ct)
    {
        var viewer = await GetViewerAsync(ct);
        var message = await messaging.GetMessageForUpdateAsync(messageId, ct);
        if (message is null || message.SenderId != viewer.UserId)
        {
            throw new NotFoundException("MSG_MESSAGE_NOT_FOUND", "Không tìm thấy tin nhắn.");
        }

        var conversation = await GetParticipatingAsync(viewer, message.ConversationId, ct);
        var context = await LoadContextAsync(viewer, [conversation], ct);

        message.DeletedAt = Now;
        await unitOfWork.SaveChangesAsync(ct);

        var payload = new MessageDeletedDto(conversation.Id, message.Id);
        realtime.Enqueue(viewer.UserId, RealtimeEvents.MessageDeleted, payload);
        realtime.Enqueue(CounterpartUserId(context, conversation), RealtimeEvents.MessageDeleted, payload);
    }

    // ---------- Quyền và dữ liệu hiển thị ----------

    private sealed record Viewer(Guid UserId, bool IsShop, Shop? Shop);

    /// <summary>Dữ liệu đọc theo lô để mô tả một hoặc nhiều cuộc trò chuyện.</summary>
    private sealed record Context(
        Viewer Viewer,
        IReadOnlyDictionary<Guid, User> Users,
        IReadOnlyDictionary<Guid, ShopCard> Shops,
        HashSet<Guid> Blocked,
        HashSet<Guid> Matched,
        HashSet<Guid> Connected,
        HashSet<Guid> CustomerMessaged,
        HashSet<Guid> Booked);

    private async Task<Viewer> GetViewerAsync(CancellationToken ct)
    {
        var userId = currentUser.UserId!.Value;
        return currentUser.Role switch
        {
            Roles.Member => new Viewer(userId, false, null),
            Roles.Shop => new Viewer(userId, true, await shops.GetByOwnerAsync(userId, ct)),
            _ => throw new ForbiddenException("MSG_ROLE_NOT_ALLOWED", "Chức năng chỉ dành cho Member và Shop."),
        };
    }

    private static void RequireMember(Viewer viewer)
    {
        if (viewer.IsShop)
        {
            throw new ForbiddenException("MSG_MEMBER_ONLY", "Chức năng chỉ dành cho Member.");
        }
    }

    /// <summary>Cuộc trò chuyện mà người gọi là một bên; không phải thì trả 404, không lộ sự tồn tại.</summary>
    private async Task<Conversation> GetParticipatingAsync(Viewer viewer, Guid id, CancellationToken ct)
    {
        var conversation = await messaging.GetConversationAsync(id, ct);
        var participates = conversation is not null && (viewer.IsShop
            ? conversation.Type == ConversationType.Shop && conversation.ShopId == viewer.Shop?.Id
            : conversation.User1Id == viewer.UserId
              || (conversation.Type == ConversationType.Direct && conversation.User2Id == viewer.UserId));
        return participates ? conversation! : throw ConversationNotFound();
    }

    private async Task<Context> LoadContextAsync(Viewer viewer, IReadOnlyList<Conversation> conversations, CancellationToken ct)
    {
        var userIds = conversations
            .SelectMany(c => new[] { c.User1Id, c.User2Id ?? c.User1Id })
            .Append(viewer.UserId)
            .Distinct()
            .ToList();
        var shopIds = conversations.Where(c => c.ShopId is not null).Select(c => c.ShopId!.Value).Distinct().ToList();

        var directOthers = conversations
            .Where(c => c.Type == ConversationType.Direct)
            .Select(c => c.User1Id == viewer.UserId ? c.User2Id!.Value : c.User1Id)
            .Distinct()
            .ToList();
        var customers = conversations.Where(c => c.Type == ConversationType.Shop).Select(c => c.User1Id).Distinct().ToList();
        var shopConversationIds = conversations.Where(c => c.Type == ConversationType.Shop).Select(c => c.Id).ToList();

        return new Context(
            viewer,
            (await users.GetManyAsync(userIds, ct)).ToDictionary(u => u.Id),
            shopIds.Count > 0 ? await shops.GetCardsAsync(shopIds, ct) : new Dictionary<Guid, ShopCard>(),
            await relationships.GetBlockedEitherIdsAsync(viewer.UserId, ct),
            directOthers.Count > 0 ? await relationships.GetActiveMatchPartnerIdsAsync(viewer.UserId, directOthers, ct) : [],
            directOthers.Count > 0 ? await relationships.GetConnectedIdsAsync(viewer.UserId, directOthers, ct) : [],
            viewer.IsShop && shopConversationIds.Count > 0
                ? await messaging.GetConversationsWithCustomerMessageAsync(shopConversationIds, ct)
                : [],
            viewer is { IsShop: true, Shop: { } shop } && customers.Count > 0
                ? await bookings.GetCustomersWithBookingsAsync(shop.Id, customers, ct)
                : []);
    }

    /// <summary>BR-ACC-07: bên kia đã tự khóa (hoặc đã xóa) thì cuộc trò chuyện bị ẩn.</summary>
    private static bool IsHidden(Context context, Conversation c)
    {
        if (c.Type == ConversationType.Shop && !context.Viewer.IsShop)
        {
            return !context.Shops.TryGetValue(c.ShopId!.Value, out var card) || card.OwnerStatus == UserStatus.Deactivated;
        }

        return !context.Users.TryGetValue(CounterpartUserId(context, c), out var other)
            || other.Status == UserStatus.Deactivated;
    }

    private static void EnsureVisible(Context context, Conversation c)
    {
        if (IsHidden(context, c))
        {
            throw ConversationNotFound();
        }
    }

    /// <summary>
    /// BR-MSG-05. Hai người dùng: match active hoặc kết nối accepted (BR-MSG-02, BR-MSG-03).
    /// Khách gửi Shop: Shop đã duyệt và tài khoản Shop active (BR-MSG-08, BR-MSG-10).
    /// Shop gửi khách: khách không bị khóa (BR-MSG-10: khách bị khóa thì cả hai bên chỉ xem), và khách đã nhắn trước
    /// hoặc có đơn đặt chỗ với quán (BR-MSG-09).
    /// Chặn nhau thì không gửi được (BR-MAT-11, BR-MAT-24).
    /// </summary>
    private static (bool CanSend, string? Reason) CanSend(Context context, Conversation c)
    {
        if (c.Type == ConversationType.Direct)
        {
            var other = CounterpartUserId(context, c);
            if (context.Blocked.Contains(other))
            {
                return (false, Blocked);
            }

            return context.Matched.Contains(other) || context.Connected.Contains(other)
                ? (true, null)
                : (false, NoRelationship);
        }

        var card = context.Shops[c.ShopId!.Value];
        if (context.Viewer.IsShop)
        {
            if (context.Blocked.Contains(c.User1Id))
            {
                return (false, Blocked);
            }

            if (context.Users[c.User1Id].Status != UserStatus.Active)
            {
                return (false, CustomerUnavailable);
            }

            return context.CustomerMessaged.Contains(c.Id) || context.Booked.Contains(c.User1Id)
                ? (true, null)
                : (false, CustomerNotEligible);
        }

        if (context.Blocked.Contains(card.OwnerUserId))
        {
            return (false, Blocked);
        }

        return card.Status == ShopStatus.Approved && card.OwnerStatus == UserStatus.Active
            ? (true, null)
            : (false, ShopUnavailable);
    }

    /// <summary>Tài khoản bên kia: người dùng kia, chủ quán (khi tôi là khách), hoặc khách (khi tôi là Shop).</summary>
    private static Guid CounterpartUserId(Context context, Conversation c) => c.Type switch
    {
        ConversationType.Direct => c.User1Id == context.Viewer.UserId ? c.User2Id!.Value : c.User1Id,
        _ when context.Viewer.IsShop => c.User1Id,
        _ => context.Shops[c.ShopId!.Value].OwnerUserId,
    };

    private async Task<ConversationDto> DescribeOneAsync(Viewer viewer, Conversation conversation, CancellationToken ct) =>
        (await DescribeAsync(viewer, [conversation], ct)).GetValueOrDefault(conversation.Id) ?? throw ConversationNotFound();

    /// <summary>Mô tả các cuộc trò chuyện nhìn từ người gọi; cuộc trò chuyện bị ẩn không có trong kết quả.</summary>
    private async Task<IReadOnlyDictionary<Guid, ConversationDto>> DescribeAsync(
        Viewer viewer, IReadOnlyList<Conversation> conversations, CancellationToken ct)
    {
        if (conversations.Count == 0)
        {
            return new Dictionary<Guid, ConversationDto>();
        }

        var context = await LoadContextAsync(viewer, conversations, ct);
        var ids = conversations.Select(c => c.Id).ToList();
        var last = await messaging.GetLastMessagesAsync(ids, ct);
        var unread = await messaging.CountUnreadAsync(ids, viewer.UserId, ct);

        var result = new Dictionary<Guid, ConversationDto>();
        foreach (var c in conversations.Where(c => !IsHidden(context, c)))
        {
            var (canSend, reason) = CanSend(context, c);
            var counterpart = c.Type == ConversationType.Shop && !viewer.IsShop
                ? ShopParticipant(context.Shops[c.ShopId!.Value])
                : UserParticipant(context.Users[CounterpartUserId(context, c)]);
            result[c.Id] = new ConversationDto(
                c.Id,
                Naming.ToSnakeCase(c.Type.ToString()),
                counterpart,
                last.TryGetValue(c.Id, out var m) ? ToMessageDto(context, c, m) : null,
                unread.GetValueOrDefault(c.Id),
                canSend,
                reason,
                c.LastMessageAt);
        }

        return result;
    }

    /// <summary>BR-MSG-04: tin do tài khoản Shop gửi hiện dưới tên và ảnh của quán.</summary>
    private MessageDto ToMessageDto(Context context, Conversation c, Message m)
    {
        var sender = c.Type == ConversationType.Shop && m.SenderId != c.User1Id
                     && context.Shops.TryGetValue(c.ShopId!.Value, out var card)
            ? ShopParticipant(card)
            : context.Users.TryGetValue(m.SenderId, out var u)
                ? UserParticipant(u)
                : new ParticipantDto("user", m.SenderId, m.SenderId, string.Empty, null);
        var deleted = m.DeletedAt is not null;
        return new MessageDto(m.Id, m.ConversationId, sender, deleted ? null : m.Content, deleted, m.ReadAt, m.CreatedAt);
    }

    private static ParticipantDto UserParticipant(User u) => new("user", u.Id, u.Id, u.FullName, u.AvatarUrl);

    private ParticipantDto ShopParticipant(ShopCard s) =>
        new("shop", s.ShopId, s.OwnerUserId, s.BusinessName, urls.ResolveOrNull(s.ImageUrl));

    /// <summary>Tạo cuộc trò chuyện; hai request mở cùng lúc thì unique index chặn bản sau, trả cuộc trò chuyện đã có.</summary>
    private async Task<ConversationDto> CreateAsync(
        Viewer viewer, Conversation conversation, string uniqueIndex,
        Func<CancellationToken, Task<Conversation?>> findExisting, CancellationToken ct)
    {
        messaging.AddConversation(conversation);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return await DescribeOneAsync(viewer, conversation, ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == uniqueIndex)
        {
            var existing = await findExisting(ct) ?? throw ConversationNotFound();
            return await DescribeOneAsync(viewer, existing, ct);
        }
    }

    private static (DateTime? At, Guid? Id) DecodeCursor(string? cursor)
    {
        if (cursor is null)
        {
            return (null, null);
        }

        return Cursor.TryDecode(cursor, out var at, out var id)
            ? (at, id)
            : throw new AppException("MSG_INVALID_CURSOR", "Con trỏ phân trang không hợp lệ.");
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private static AppException CannotStart(string reason) => new(
        "MSG_CANNOT_START", "Chưa bắt đầu được cuộc trò chuyện này.", 403,
        new Dictionary<string, object?> { ["reason"] = reason });

    private static NotFoundException ConversationNotFound() =>
        new("MSG_CONVERSATION_NOT_FOUND", "Không tìm thấy cuộc trò chuyện.");

    private static NotFoundException UserNotFound() => new("MSG_USER_NOT_FOUND", "Không tìm thấy người dùng.");
}
