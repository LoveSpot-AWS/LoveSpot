using System.Text.Json;
using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;
using Microsoft.Extensions.Logging;

namespace Lovespot.Business.AiPlans;

/// <summary>Người gọi AI: Member (UserId), hoặc Guest (IP đã băm, BR-AI-19).</summary>
public sealed record AiCaller(Guid? UserId, string? ClientIpHash)
{
    public bool IsGuest => UserId is null;
}

/// <summary>Người gọi AiPlans: Member; Guest chỉ dùng AI gợi ý và tạo bản nháp plan (BR-AI-01, BR-AI-11, BR-AI-19).</summary>
public sealed class AiAccess(
    ICurrentUser currentUser,
    IRequestClient client,
    IClientIpHasher ipHasher,
    IRelationshipRepository relationships,
    IUserRepository users)
{
    /// <summary>
    /// BR-AI-01: chưa đăng nhập là Guest, đếm lượt theo IP (BR-AI-19). Đã đăng nhập thì phải là Member (Shop:
    /// AI_SHOP_NOT_ALLOWED, BR-AI-11). Lớp API bảo đảm người có token đều đã có tài khoản active (policy AiCaller), nên
    /// không có dòng users ở đây nghĩa là Guest.
    /// </summary>
    public AiCaller ResolveCaller()
    {
        if (currentUser.UserId is null && currentUser.Role is null)
        {
            var ip = client.IpAddress
                ?? throw new AppException("AI_CLIENT_UNKNOWN", "Không xác định được địa chỉ IP của bạn.");
            return new AiCaller(null, ipHasher.Hash(ip));
        }

        return new AiCaller(RequireMember(), null);
    }

    /// <summary>BR-AI-11: tài khoản Shop không dùng AI, không có plan; kiểm tra trước bước hạn mức (BR-AI-02).</summary>
    public Guid RequireMember() => currentUser.Role switch
    {
        Roles.Member => currentUser.UserId!.Value,
        Roles.Shop => throw new ForbiddenException("AI_SHOP_NOT_ALLOWED", "Tài khoản Shop không dùng AI gợi ý và plan hẹn hò."),
        _ => throw new ForbiddenException("AI_MEMBER_ONLY", "Chức năng chỉ dành cho Member."),
    };

    public Guid? UserId => currentUser.UserId;

    /// <summary>Couple đang active của người dùng; không có thì AI_NO_COUPLE.</summary>
    public async Task<Couple> RequireActiveCoupleAsync(Guid userId, CancellationToken ct) =>
        await relationships.GetCoupleOfUserForUpdateAsync(userId, CoupleStatus.Active, ct)
        ?? throw new ConflictException("AI_NO_COUPLE", "Bạn chưa có Couple đang hoạt động.");

    /// <summary>BR-AI-06: sở thích của người dùng, và của người kia khi gợi ý cho Couple.</summary>
    public async Task<(IReadOnlyList<string> Mine, IReadOnlyList<string> Partner)> InterestsAsync(
        Guid userId, bool forCouple, CancellationToken ct)
    {
        var partnerId = forCouple ? CoupleRules.Partner(await RequireActiveCoupleAsync(userId, ct), userId) : (Guid?)null;
        var ids = partnerId is { } p ? new[] { userId, p } : new[] { userId };
        var interests = await users.GetInterestsOfAsync(ids, ct);
        IReadOnlyList<string> Names(Guid id) => interests.TryGetValue(id, out var tags) ? tags.Select(t => t.Name).ToList() : [];
        return (Names(userId), partnerId is { } pid ? Names(pid) : []);
    }

    /// <summary>
    /// BR-AI-06, BR-AI-19: Member lấy sở thích từ hồ sơ (bỏ qua <paramref name="typed"/>); Guest dùng sở thích nhập tay
    /// và không gợi ý cho Couple được.
    /// </summary>
    public async Task<(IReadOnlyList<string> Mine, IReadOnlyList<string> Partner)> InterestsAsync(
        AiCaller caller, bool forCouple, IReadOnlyList<string>? typed, CancellationToken ct)
    {
        if (caller.UserId is { } userId)
        {
            return await InterestsAsync(userId, forCouple, ct);
        }

        if (forCouple)
        {
            throw new ForbiddenException("AI_LOGIN_REQUIRED", "Gợi ý cho Couple cần đăng nhập.");
        }

        var mine = (typed ?? []).Select(i => i.Trim()).Where(i => i.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return (mine, []);
    }
}

public interface IAiService
{
    Task<AiQuotaDto> GetQuotaAsync(CancellationToken ct);
    Task<PlaceSuggestionsDto> SuggestPlacesAsync(PlaceSuggestionRequest request, CancellationToken ct);
    Task<PlanDraftDto> GeneratePlanAsync(PlanGenerationRequest request, CancellationToken ct);

    /// <summary>Trợ lý chat (BR-AI-20..23).</summary>
    Task<ChatReplyDto> ChatAsync(ChatRequest request, CancellationToken ct);

    Task<PageResult<ChatConversationDto>> ListChatConversationsAsync(PageQuery page, CancellationToken ct);
    Task<ChatConversationDetailDto> GetChatConversationAsync(Guid id, CancellationToken ct);
    Task DeleteChatConversationAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// UC-AI-01 Gợi ý địa điểm, UC-AI-02 Tạo plan. Backend lọc sẵn tối đa 50 địa điểm active rồi gửi cho couple-ai-api
/// (docs/couple-ai-api-contract.md). Hạn mức kiểm tra trước khi gọi, dưới khóa theo người dùng.
/// </summary>
public sealed class AiService(
    AiAccess access,
    IAiPlansRepository aiPlans,
    IBillingRepository billing,
    ISystemSettings settings,
    IAiClient ai,
    IExclusiveLock locks,
    TimeProvider clock,
    IValidator<PlaceSuggestionRequest> suggestionValidator,
    IValidator<PlanGenerationRequest> planValidator,
    IValidator<ChatRequest> chatValidator,
    IValidator<PageQuery> pageValidator,
    IUnitOfWork unitOfWork,
    ILogger<AiService> logger) : IAiService
{
    public const int CandidateLimit = 50;
    private static readonly TimeOnly DefaultStartTime = new(18, 0);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public const string GuestPackageName = "Guest";

    /// <summary>Lượt của Member theo gói (BR-AI-02), của Guest theo IP (BR-AI-19).</summary>
    public async Task<AiQuotaDto> GetQuotaAsync(CancellationToken ct) =>
        await QuotaAsync(access.ResolveCaller(), ct);

    /// <summary>UC-AI-01. BR-AI-02, BR-AI-04: hết lượt thì 429 AI_QUOTA_EXCEEDED. BR-AI-05, BR-AI-15: lưu mọi lần gọi, chỉ tính lượt khi có kết quả.</summary>
    public async Task<PlaceSuggestionsDto> SuggestPlacesAsync(PlaceSuggestionRequest request, CancellationToken ct)
    {
        await suggestionValidator.ValidateAndThrowAsync(request, ct);
        var caller = access.ResolveCaller();
        var (mine, partner) = await access.InterestsAsync(caller, request.ForCouple, request.Interests, ct);
        var candidates = await CandidatesAsync(request.Area, request.BudgetMax, request.CategoryIds, request.TagIds, [.. mine, .. partner], ct);

        var aiRequest = new AiPlaceSuggestionRequest(
            mine, partner, request.BudgetMax, request.Note, request.Limit, candidates.Select(ToCandidate).ToList());
        var (row, result) = await CallAsync(caller, AiRequestType.Place, aiRequest, async c =>
        {
            var answer = await ai.SuggestPlacesAsync(aiRequest, c);
            // Chỉ nhận id nằm trong danh sách ứng viên đã gửi.
            var valid = answer.Places.Where(p => candidates.Any(x => x.Place.Id == p.PlaceId))
                .DistinctBy(p => p.PlaceId)
                .OrderBy(p => p.Rank)
                .Take(request.Limit)
                .ToList();
            return valid.Count == 0
                ? throw new AiServiceException("AI không chọn được địa điểm hợp lệ.")
                : (answer with { Places = valid }, answer.TokensUsed);
        }, ct);

        var byId = candidates.ToDictionary(c => c.Place.Id);
        var places = result.Places
            .Select((p, i) => new SuggestedPlaceDto(PlanMapper.ToPlaceDto(byId[p.PlaceId]), i + 1, p.Reason))
            .ToList();
        return new PlaceSuggestionsDto(row.Id, places, await QuotaAsync(caller, ct));
    }

    /// <summary>
    /// UC-AI-02: bản nháp plan (BR-AI-06); Member lưu bằng POST /api/plans kèm requestId. Tính lượt như UC-AI-01.
    /// Guest chỉ xem, không lưu được (BR-AI-19): lần gọi không có user_id nên PlanService từ chối requestId đó.
    /// </summary>
    public async Task<PlanDraftDto> GeneratePlanAsync(PlanGenerationRequest request, CancellationToken ct)
    {
        await planValidator.ValidateAndThrowAsync(request, ct);
        var caller = access.ResolveCaller();
        if (request.PlanDate < VietnamTime.Today(clock))
        {
            throw new AppException("AI_PLAN_DATE_PAST", "Ngày hẹn phải từ hôm nay trở đi.");
        }

        var (mine, partner) = await access.InterestsAsync(caller, request.ForCouple, request.Interests, ct);
        var candidates = await CandidatesAsync(request.Area, request.BudgetMax, request.CategoryIds, null, [.. mine, .. partner], ct);
        if (candidates.Count < request.Stops)
        {
            throw NoPlaces();
        }

        var aiRequest = new AiPlanRequest(
            request.PlanDate, request.StartTime ?? DefaultStartTime, request.Stops, mine, partner, request.BudgetMax,
            request.Note, candidates.Select(ToCandidate).ToList());
        var (row, result) = await CallAsync(caller, AiRequestType.Plan, aiRequest, async c =>
        {
            var answer = await ai.GeneratePlanAsync(aiRequest, c);
            var stops = answer.Stops.Where(s => candidates.Any(x => x.Place.Id == s.PlaceId))
                .OrderBy(s => s.Order)
                .Take(request.Stops)
                .ToList();
            return stops.Count == 0
                ? throw new AiServiceException("AI không tạo được chặng hợp lệ.")
                : (answer with { Stops = stops }, answer.TokensUsed);
        }, ct);

        var byId = candidates.ToDictionary(c => c.Place.Id);
        var items = result.Stops
            .Select(s => new DraftItemDto(PlanMapper.ToPlaceDto(byId[s.PlaceId]), s.StartTime, s.Reason))
            .ToList();
        return new PlanDraftDto(row.Id, result.Title, request.PlanDate, request.ForCouple, items, await QuotaAsync(caller, ct));
    }

    /// <summary>
    /// UC trợ lý chat. BR-AI-20: chỉ gửi cho AI địa điểm active liên quan câu hỏi. BR-AI-21: ngoài phạm vi thì trả câu cố
    /// định. BR-AI-22: Member không giới hạn, Guest tối đa ai.guest_chat_daily_limit tin mỗi ngày rồi phải đăng nhập; không
    /// trừ lượt AI mỗi ngày. BR-AI-23: lưu lịch sử của Member.
    /// </summary>
    public async Task<ChatReplyDto> ChatAsync(ChatRequest request, CancellationToken ct)
    {
        await chatValidator.ValidateAndThrowAsync(request, ct);
        var caller = access.ResolveCaller();
        var question = request.Message!.Trim();

        AiChatConversation? conversation = null;
        IReadOnlyList<AiChatTurn> history;
        if (request.ConversationId is { } conversationId)
        {
            if (caller.UserId is not { } userId)
            {
                throw new ForbiddenException("AI_LOGIN_REQUIRED", "Lưu và xem lại cuộc trò chuyện cần đăng nhập.");
            }

            conversation = await RequireOwnConversationAsync(conversationId, userId, ct);
            history = (await aiPlans.GetLatestChatMessagesAsync(conversationId, ChatRules.HistoryTurns, ct))
                .Select(m => new AiChatTurn(m.Role == AiChatRole.User ? "user" : "assistant", m.Content))
                .ToList();
        }
        else
        {
            // BR-AI-23: Guest không có lịch sử trên hệ thống; trình duyệt gửi lại vài tin trước. Member mới thì bắt đầu trống.
            history = caller.IsGuest
                ? (request.History ?? []).TakeLast(ChatRules.HistoryTurns)
                    .Select(t => new AiChatTurn(t.Role!.ToLowerInvariant(), t.Content!.Trim()))
                    .ToList()
                : [];
        }

        // Câu hỏi nối tiếp ("quán đó giá bao nhiêu?") dùng thêm từ khóa của câu hỏi trước.
        var previous = history.LastOrDefault(t => t.Role == "user")?.Content;
        var places = await aiPlans.GetCandidatesAsync(
            new AiCandidateFilter(PlaceStatus.Active, null, null, null, null, null, [], [],
                ChatTerms.Extract(previous is null ? question : $"{previous} {question}")),
            ChatRules.Places, ct);
        if (places.Count == 0)
        {
            // Không có dữ liệu để trả lời: không gọi AI, không tính tin (BR-AI-21).
            return new ChatReplyDto(conversation?.Id, false, ChatRules.Refusal, [],
                caller.ClientIpHash is { } guestIp ? (await GuestChatStatusAsync(guestIp, ct)).Remaining : null);
        }

        var byId = places.ToDictionary(p => p.Place.Id);
        var aiRequest = new AiChatRequest(history, question, places.Select(ToChatPlace).ToList());
        var (_, result) = await CallAsync(caller, AiRequestType.Chat, aiRequest, async c =>
            {
                var answer = await ai.ChatAsync(aiRequest, c);
                if (answer.InScope && string.IsNullOrWhiteSpace(answer.Answer))
                {
                    throw new AiServiceException("AI trả lời rỗng.");
                }

                return (answer with { PlaceIds = answer.PlaceIds.Where(byId.ContainsKey).Distinct().ToList() }, answer.TokensUsed);
            }, ct,
            guard: c => GuestChatGuardAsync(caller, c), // BR-AI-22: thay cho lượt AI mỗi ngày
            onAnswered: (row, answer) =>
            {
                if (caller.UserId is { } userId)
                {
                    conversation = SaveChatTurn(userId, conversation, question, answer, row.Id);
                }
            });

        return new ChatReplyDto(
            conversation?.Id,
            result.InScope,
            result.InScope ? result.Answer!.Trim() : ChatRules.Refusal,
            result.PlaceIds.Select(id => PlanMapper.ToPlaceDto(byId[id])).ToList(),
            caller.ClientIpHash is { } ip ? (await GuestChatStatusAsync(ip, ct)).Remaining : null);
    }

    /// <summary>BR-AI-22: tin trợ lý đã trả lời hôm nay cho IP của Guest, so với ai.guest_chat_daily_limit.</summary>
    private async Task<(int Limit, int Used, int Remaining, DateTime ResetsAt)> GuestChatStatusAsync(
        string clientIpHash, CancellationToken ct)
    {
        var limit = await settings.GetRequiredAsync<int>(SettingKeys.GuestChatDailyLimit, ct);
        var today = VietnamTime.Today(clock);
        var used = await aiPlans.CountGuestChatsSinceAsync(clientIpHash, VietnamTime.StartOfDayUtc(today), ct);
        return (limit, used, Math.Max(0, limit - used), VietnamTime.StartOfDayUtc(today.AddDays(1)));
    }

    /// <summary>BR-AI-22: Member không giới hạn; Guest hết số tin trong ngày thì 429 AI_CHAT_LOGIN_REQUIRED (web mời đăng nhập).</summary>
    private async Task GuestChatGuardAsync(AiCaller caller, CancellationToken ct)
    {
        if (caller.ClientIpHash is not { } ip || caller.UserId is not null)
        {
            return;
        }

        var status = await GuestChatStatusAsync(ip, ct);
        if (status.Remaining <= 0)
        {
            throw new AppException(
                "AI_CHAT_LOGIN_REQUIRED",
                $"Bạn đã hỏi {status.Limit} câu hôm nay. Đăng nhập để tiếp tục chat với trợ lý, không giới hạn.",
                429,
                new Dictionary<string, object?>
                {
                    ["limit"] = status.Limit,
                    ["used"] = status.Used,
                    ["resetsAt"] = status.ResetsAt,
                });
        }
    }

    /// <summary>BR-AI-23: cuộc trò chuyện của Member, mới cập nhật trước.</summary>
    public async Task<PageResult<ChatConversationDto>> ListChatConversationsAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var me = access.RequireMember();
        var rows = await aiPlans.ListChatConversationsAsync(me, page.Skip, page.Take, ct);
        return page.ToResult(rows, c => new ChatConversationDto(c.Id, c.Title, c.CreatedAt, c.UpdatedAt));
    }

    /// <summary>BR-AI-23: xem lại cuộc trò chuyện của mình; của người khác thì như không tồn tại.</summary>
    public async Task<ChatConversationDetailDto> GetChatConversationAsync(Guid id, CancellationToken ct)
    {
        var me = access.RequireMember();
        var conversation = await RequireOwnConversationAsync(id, me, ct);
        var messages = await aiPlans.GetLatestChatMessagesAsync(id, ChatRules.ViewMessages, ct);
        var placeIds = messages.SelectMany(m => m.PlaceIds).Distinct().ToList();
        var places = placeIds.Count == 0 ? new Dictionary<Guid, PlaceWithTags>() : await aiPlans.GetPlacesAsync(placeIds, ct);
        return new ChatConversationDetailDto(
            conversation.Id,
            conversation.Title,
            messages.Select(m => new ChatMessageDto(
                    m.Id,
                    m.Role == AiChatRole.User ? "user" : "assistant",
                    m.Content,
                    m.PlaceIds.Where(places.ContainsKey).Select(p => PlanMapper.ToPlaceDto(places[p])).ToList(),
                    m.CreatedAt))
                .ToList());
    }

    /// <summary>BR-AI-23: Member xóa cuộc trò chuyện của mình (xóa mềm).</summary>
    public async Task DeleteChatConversationAsync(Guid id, CancellationToken ct)
    {
        var me = access.RequireMember();
        var conversation = await RequireOwnConversationAsync(id, me, ct);
        conversation.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<AiChatConversation> RequireOwnConversationAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var conversation = await aiPlans.GetChatConversationForUpdateAsync(id, ct);
        return conversation is not null && conversation.UserId == userId
            ? conversation
            : throw new NotFoundException("AI_CHAT_NOT_FOUND", "Không tìm thấy cuộc trò chuyện.");
    }

    /// <summary>Lưu câu hỏi và câu trả lời (hoặc câu từ chối BR-AI-21) trong cùng transaction với lần gọi AI.</summary>
    private AiChatConversation SaveChatTurn(
        Guid userId, AiChatConversation? conversation, string question, AiChatResult answer, Guid requestId)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (conversation is null)
        {
            conversation = new AiChatConversation
            {
                UserId = userId,
                Title = question.Length <= ChatRules.TitleMax ? question : question[..ChatRules.TitleMax].TrimEnd(),
                CreatedAt = now,
            };
            aiPlans.AddChatConversation(conversation);
        }
        else
        {
            conversation.UpdatedAt = now;
        }

        aiPlans.AddChatMessage(new AiChatMessage
        {
            ConversationId = conversation.Id, Role = AiChatRole.User, Content = question, CreatedAt = now,
        });
        aiPlans.AddChatMessage(new AiChatMessage
        {
            ConversationId = conversation.Id,
            Role = AiChatRole.Assistant,
            Content = answer.InScope ? answer.Answer!.Trim() : ChatRules.Refusal,
            PlaceIds = answer.PlaceIds.ToList(),
            AiRequestId = requestId,
            CreatedAt = now.AddTicks(10), // Sau câu hỏi 1 micro giây: thứ tự hiển thị ổn định.
        });
        return conversation;
    }

    private static AiChatPlace ToChatPlace(PlaceWithTags p) => new(
        p.Place.Id, p.Place.Name, p.CategoryName, p.Place.Address, p.Place.PriceMin, p.Place.PriceMax, p.Tags);

    /// <summary>
    /// Dưới khóa theo người dùng, hoặc theo IP đã băm với Guest (BR-AI-15, BR-AI-19): đếm lượt, gọi AI, lưu lần gọi;
    /// hai request đồng thời không vượt hạn mức. AI lỗi thì vẫn lưu với response trống (không tính lượt, BR-AI-05)
    /// rồi trả 503 AI_UNAVAILABLE sau khi đã commit.
    /// <paramref name="guard"/>: kiểm tra giới hạn riêng thay cho lượt AI mỗi ngày, chạy dưới khóa (trợ lý chat, BR-AI-22);
    /// lần gọi Chat không được đếm vào lượt (IAiPlansRepository.CountAnsweredSinceAsync bỏ loại Chat).
    /// <paramref name="onAnswered"/>: ghi thêm dữ liệu trong cùng transaction khi có kết quả.
    /// </summary>
    private async Task<(AiRequest Row, TResult Result)> CallAsync<TRequest, TResult>(
        AiCaller caller,
        AiRequestType type,
        TRequest prompt,
        Func<CancellationToken, Task<(TResult Result, int? TokensUsed)>> call,
        CancellationToken ct,
        Func<CancellationToken, Task>? guard = null,
        Action<AiRequest, TResult>? onAnswered = null)
    {
        AiRequest row = null!;
        TResult result = default!;
        var failed = false;

        await locks.RunAsync(LockKey(caller), async c =>
        {
            if (guard is not null)
            {
                await guard(c);
            }
            else if (await QuotaAsync(caller, c) is { Remaining: <= 0 } quota)
            {
                throw await QuotaExceededAsync(caller, quota, c);
            }

            row = new AiRequest
            {
                UserId = caller.UserId,
                ClientIpHash = caller.ClientIpHash,
                Type = type,
                Prompt = JsonSerializer.Serialize(prompt, Json),
                CreatedAt = clock.GetUtcNow().UtcDateTime,
            };
            try
            {
                var (answer, tokens) = await call(c);
                result = answer;
                row.Response = JsonSerializer.Serialize(answer, Json);
                row.TokensUsed = tokens;
                onAnswered?.Invoke(row, answer);
            }
            catch (AiServiceException ex)
            {
                logger.LogWarning(ex, "Gọi AI thất bại cho {Caller}.", caller.UserId?.ToString() ?? "Guest");
                failed = true;
            }

            aiPlans.AddRequest(row);
        }, ct);

        if (failed)
        {
            throw new AppException("AI_UNAVAILABLE", "Dịch vụ AI đang gặp sự cố, bạn không bị trừ lượt. Thử lại sau.", 503,
                new Dictionary<string, object?> { ["requestId"] = row.Id });
        }

        return (row, result);
    }

    /// <summary>Khóa advisory: theo người dùng; Guest theo IP đã băm.</summary>
    public static long LockKey(AiCaller caller) => caller.UserId is { } userId
        ? PairLock.Key("ai-user", userId, userId)
        : BitConverter.ToInt64(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.ASCII.GetBytes($"ai-guest:{caller.ClientIpHash}")), 0);

    /// <summary>
    /// 429 kèm dailyQuota, used, resetsAt. Guest: AI_GUEST_QUOTA_EXCEEDED (BR-AI-19). Member: AI_QUOTA_EXCEEDED; chỉ nhắc
    /// nâng cấp gói khi đang bán gói (BR-AI-18).
    /// </summary>
    private async Task<AppException> QuotaExceededAsync(AiCaller caller, AiQuotaDto quota, CancellationToken ct)
    {
        var details = new Dictionary<string, object?>
        {
            ["dailyQuota"] = quota.DailyQuota,
            ["used"] = quota.Used,
            ["resetsAt"] = quota.ResetsAt,
            ["packageName"] = quota.PackageName,
        };
        if (caller.IsGuest)
        {
            return new AppException(
                "AI_GUEST_QUOTA_EXCEEDED",
                "Bạn đã dùng hết lượt AI miễn phí hôm nay. Đăng nhập để có thêm lượt, hoặc quay lại sau 0 giờ.", 429, details);
        }

        var salesEnabled = await settings.GetOptionalAsync<bool>(SettingKeys.SalesEnabled, ct);
        return new AppException(
            "AI_QUOTA_EXCEEDED",
            salesEnabled
                ? "Bạn đã dùng hết lượt AI hôm nay. Nâng cấp gói để có thêm lượt."
                : "Bạn đã dùng hết lượt AI hôm nay. Lượt mới được cấp lúc 0 giờ.",
            429, details);
    }

    private Task<AiQuotaDto> QuotaAsync(AiCaller caller, CancellationToken ct) =>
        caller.UserId is { } userId ? QuotaAsync(userId, ct) : GuestQuotaAsync(caller.ClientIpHash!, ct);

    /// <summary>BR-AI-19: ai.guest_daily_quota lượt mỗi IP mỗi ngày, đếm lần gọi có kết quả từ 0 giờ giờ Việt Nam.</summary>
    private async Task<AiQuotaDto> GuestQuotaAsync(string clientIpHash, CancellationToken ct)
    {
        var quota = await settings.GetRequiredAsync<int>(SettingKeys.GuestDailyQuota, ct);
        var today = VietnamTime.Today(clock);
        var used = await aiPlans.CountGuestAnsweredSinceAsync(clientIpHash, VietnamTime.StartOfDayUtc(today), ct);
        return new AiQuotaDto(
            GuestPackageName, quota, used, Math.Max(0, quota - used), VietnamTime.StartOfDayUtc(today.AddDays(1)));
    }

    /// <summary>
    /// BR-AI-02: lượt mỗi ngày là ai_quota của gói đang dùng, đọc lúc gọi nên Admin sửa là áp dụng ngay (BR-AI-10).
    /// Gói đã quá end_at mà việc định kỳ chưa kịp chuyển expired thì tính theo gói Free (BR-AI-03).
    /// Đếm lần gọi có kết quả từ 0 giờ giờ Việt Nam (BR-AI-15).
    /// </summary>
    private async Task<AiQuotaDto> QuotaAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var current = await billing.GetSubscriptionWithPackageAsync(userId, SubscriptionStatus.Active, ct);
        var package = current?.Package;
        if (current is null || current.Subscription.EndAt is { } end && end <= now)
        {
            var freeId = await settings.GetRequiredAsync<int>(SettingKeys.FreePackageId, ct);
            package = await billing.GetPackageAsync(freeId, ct);
        }

        var today = VietnamTime.Today(clock);
        var used = await aiPlans.CountAnsweredSinceAsync(userId, VietnamTime.StartOfDayUtc(today), ct);
        var quota = package?.AiQuota ?? 0;
        return new AiQuotaDto(
            package?.Name ?? string.Empty, quota, used, Math.Max(0, quota - used), VietnamTime.StartOfDayUtc(today.AddDays(1)));
    }

    /// <summary>
    /// Tối đa 50 ứng viên: quán có nhiều tag trùng tag lọc và sở thích (của cả hai người nếu là Couple) trước, rồi gần tâm
    /// khung bản đồ trước, cuối cùng mới cập nhật trước (CandidateRanking). Sở thích so theo tên với tag và danh mục của quán.
    /// </summary>
    private async Task<IReadOnlyList<PlaceWithTags>> CandidatesAsync(
        MapArea? area, int? budgetMax, IReadOnlyList<int>? categoryIds, IReadOnlyList<int>? tagIds,
        IReadOnlyList<string> interests, CancellationToken ct)
    {
        var candidates = await aiPlans.GetCandidatesAsync(
            new AiCandidateFilter(
                PlaceStatus.Active, area?.MinLat, area?.MaxLat, area?.MinLng, area?.MaxLng, budgetMax,
                categoryIds ?? [], tagIds ?? [], interests.Select(i => i.ToLowerInvariant()).Distinct().ToList()),
            CandidateLimit, ct);
        return candidates.Count == 0 ? throw NoPlaces() : candidates;
    }

    private static AiCandidatePlace ToCandidate(PlaceWithTags p) => new(
        p.Place.Id, p.Place.Name, p.CategoryName, p.Place.PriceMin, p.Place.PriceMax, p.Place.Lat, p.Place.Lng, p.Tags);

    /// <summary>Không có địa điểm phù hợp bộ lọc: không gọi AI, không tính lượt.</summary>
    private static AppException NoPlaces() =>
        new("AI_NO_PLACES", "Không có đủ địa điểm phù hợp khu vực và ngân sách đã chọn.");
}

internal static class PlanMapper
{
    public static AiPlaceDto ToPlaceDto(PlaceWithTags p) => new(
        p.Place.Id, p.Place.Name, p.Place.Address, p.CategoryName, p.Place.PriceMin, p.Place.PriceMax, p.Place.Lat,
        p.Place.Lng, p.Tags);
}
