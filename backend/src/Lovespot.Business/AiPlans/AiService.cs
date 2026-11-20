using System.Text.Json;
using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Locking;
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
}

/// <summary>
/// UC-AI-01 Gợi ý địa điểm, UC-AI-02 Tạo plan. Backend lọc sẵn tối đa 50 địa điểm active rồi gửi cho model AI
/// (docs/ai-prompt-contract.md). Hạn mức kiểm tra trước khi gọi, dưới khóa theo người dùng.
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
            .Select((p, i) => new SuggestedPlaceDto(
                PlanMapper.ToPlaceDto(byId[p.PlaceId]), i + 1, AiReasonFallback.Resolve(p.Reason, byId[p.PlaceId], request.Area)))
            .ToList();
        return new PlaceSuggestionsDto(row.Id, places, await QuotaAsync(caller, ct), result.Fallback);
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
            .Select(s => new DraftItemDto(
                PlanMapper.ToPlaceDto(byId[s.PlaceId]), s.StartTime, AiReasonFallback.Resolve(s.Reason, byId[s.PlaceId], request.Area)))
            .ToList();
        return new PlanDraftDto(
            row.Id, result.Title, request.PlanDate, request.ForCouple, items, await QuotaAsync(caller, ct), result.Fallback);
    }

    /// <summary>
    /// Dưới khóa theo người dùng, hoặc theo IP đã băm với Guest (BR-AI-15, BR-AI-19): đếm lượt, gọi AI, lưu lần gọi;
    /// hai request đồng thời không vượt hạn mức. AI lỗi thì vẫn lưu với response trống (không tính lượt, BR-AI-05)
    /// rồi trả 503 AI_UNAVAILABLE sau khi đã commit. AI trả gợi ý dự phòng (Fallback = true trong kết quả) thì response lưu
    /// kèm "fallback": true, kết quả trả bình thường nhưng không tính lượt (IAiPlansRepository.CountAnsweredSinceAsync).
    /// </summary>
    private async Task<(AiRequest Row, TResult Result)> CallAsync<TRequest, TResult>(
        AiCaller caller,
        AiRequestType type,
        TRequest prompt,
        Func<CancellationToken, Task<(TResult Result, int? TokensUsed)>> call,
        CancellationToken ct)
    {
        AiRequest row = null!;
        TResult result = default!;
        var failed = false;

        await locks.RunAsync(LockKey(caller), async c =>
        {
            var quota = await QuotaAsync(caller, c);
            if (quota.Remaining <= 0)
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
                if (row.Response.Contains("\"fallback\":true", StringComparison.Ordinal))
                {
                    logger.LogInformation("AI trả gợi ý dự phòng cho {Caller}, không tính lượt (BR-AI-15).",
                        caller.UserId?.ToString() ?? "Guest");
                }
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
