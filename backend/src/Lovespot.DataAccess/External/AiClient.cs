using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

namespace Lovespot.DataAccess.External;

// AI là service FastAPI riêng (AI_service, quyết định 17/11/2026; contract: docs/ai-prompt-contract.md). Backend lọc sẵn địa điểm
// ứng viên và gửi kèm; AI_service xếp hạng (TOPSIS, có thể thêm model ngôn ngữ), chỉ chọn trong danh sách, gợi ý giờ và viết lý do.
// Đếm lượt, lưu ai_requests, loại place_id ngoài danh sách là việc của lớp Business (BR-AI-02, BR-AI-05, BR-AI-15).

/// <summary>Một địa điểm ứng viên gửi cho AI. Giá theo VND.</summary>
public sealed record AiCandidatePlace(
    Guid Id,
    string Name,
    string Category,
    int? PriceMin,
    int? PriceMax,
    decimal Lat,
    decimal Lng,
    IReadOnlyList<string> Tags);

/// <param name="UserInterests">Sở thích của người gọi.</param>
/// <param name="PartnerInterests">Sở thích của người kia khi gợi ý cho Couple (BR-AI-06); rỗng khi không phải Couple.</param>
/// <param name="Limit">Số địa điểm tối đa trả về.</param>
public sealed record AiPlaceSuggestionRequest(
    IReadOnlyList<string> UserInterests,
    IReadOnlyList<string> PartnerInterests,
    int? BudgetMax,
    string? Note,
    int Limit,
    IReadOnlyList<AiCandidatePlace> Candidates);

/// <summary>
/// BR-PLC-19, BR-PLC-21: chỉ đọc place_id, rank, reason. Trường khác AI_service gửi kèm (rating, review_count, điểm hay phân tích
/// từ review ngoài) bị bỏ khi đọc JSON, không lưu vào ai_requests, không ra API. Reason rỗng thì Business dùng câu dự phòng.
/// </summary>
public sealed record AiPlaceChoice(Guid PlaceId, int Rank, string? Reason);

/// <param name="Fallback">
/// BR-AI-15: AI_service trả gợi ý dự phòng (xếp hạng theo điểm, không qua mô hình ngôn ngữ) vì mô hình quá tải hoặc hết hạn mức.
/// Kết quả vẫn dùng được nhưng không tính lượt. Trường "fallback" thiếu trong JSON thì là false (AI_service bản cũ).
/// </param>
/// <param name="FallbackReason">Lý do dự phòng AI_service ghi kèm ("fallback_reason"), chỉ để lưu và phân tích.</param>
public sealed record AiPlaceSuggestionResult(
    IReadOnlyList<AiPlaceChoice> Places, int? TokensUsed, bool Fallback = false, string? FallbackReason = null);

/// <param name="Stops">Số chặng cần tạo.</param>
/// <param name="StartTime">Giờ bắt đầu chặng đầu tiên, giờ Việt Nam.</param>
public sealed record AiPlanRequest(
    DateOnly PlanDate,
    TimeOnly StartTime,
    int Stops,
    IReadOnlyList<string> UserInterests,
    IReadOnlyList<string> PartnerInterests,
    int? BudgetMax,
    string? Note,
    IReadOnlyList<AiCandidatePlace> Candidates);

/// <summary>Như <see cref="AiPlaceChoice"/>: chỉ đọc place_id, order, start_time, reason (BR-PLC-19, BR-PLC-21).</summary>
public sealed record AiPlanStop(Guid PlaceId, int Order, TimeOnly StartTime, string? Reason);

/// <param name="Fallback">Như <see cref="AiPlaceSuggestionResult.Fallback"/> (BR-AI-15).</param>
public sealed record AiPlanResult(
    string Title, IReadOnlyList<AiPlanStop> Stops, int? TokensUsed, bool Fallback = false, string? FallbackReason = null);

/// <summary>Dịch vụ AI không trả được kết quả (lỗi mạng, hết thời gian, trả lỗi, dữ liệu sai).</summary>
public sealed class AiServiceException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Gọi dịch vụ AI. Lỗi gì cũng ném <see cref="AiServiceException"/>.</summary>
public interface IAiClient
{
    Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct);

    Task<AiPlanResult> GeneratePlanAsync(AiPlanRequest request, CancellationToken ct);
}

/// <summary>Chưa cấu hình dịch vụ AI: mọi lần gọi báo lỗi (Business trả AI_UNAVAILABLE, không tính lượt).</summary>
public sealed class NotConfiguredAiClient : IAiClient
{
    public Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct) =>
        throw new AiServiceException("Chưa cấu hình dịch vụ AI.");

    public Task<AiPlanResult> GeneratePlanAsync(AiPlanRequest request, CancellationToken ct) =>
        throw new AiServiceException("Chưa cấu hình dịch vụ AI.");
}

/// <summary>
/// Gọi AI_service (FastAPI) qua HTTP nội bộ: POST v1/place-suggestions, POST v1/date-plans; JSON snake_case, luôn gửi danh sách
/// ứng viên (<c>candidates</c>, id là Place.Id). Cấu hình: Ai:BaseUrl, Ai:ApiKey (khóa nội bộ, gửi header X-Api-Key; lấy từ
/// user-secrets, biến môi trường hoặc Secrets Manager, không ghi vào repo), Ai:TimeoutSeconds (mặc định 30). Mã HTTP lỗi, hết thời
/// gian, mất kết nối, JSON sai đều thành <see cref="AiServiceException"/> (Business trả AI_UNAVAILABLE, không trừ lượt, BR-AI-15).
/// </summary>
public sealed class HttpAiClient(HttpClient http) : IAiClient
{
    public const string HttpClientName = "lovespot-ai-service";
    public const string ApiKeyHeader = "X-Api-Key";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
        // BR-PLC-19, BR-PLC-21: bỏ mọi trường không có trong record kết quả (rating, review_count...), không báo lỗi.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    };

    public Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct) =>
        PostAsync<AiPlaceSuggestionRequest, AiPlaceSuggestionResult>("v1/place-suggestions", request, ct);

    public Task<AiPlanResult> GeneratePlanAsync(AiPlanRequest request, CancellationToken ct) =>
        PostAsync<AiPlanRequest, AiPlanResult>("v1/date-plans", request, ct);

    private async Task<TOut> PostAsync<TIn, TOut>(string path, TIn body, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(path, body, Json, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiServiceException($"AI_service trả {(int)response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<TOut>(Json, ct)
                ?? throw new AiServiceException("AI_service trả nội dung rỗng.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException
                                   && !ct.IsCancellationRequested)
        {
            throw new AiServiceException("Không gọi được AI_service.", ex);
        }
    }

    /// <summary>Ai:BaseUrl phải là URL http(s) tuyệt đối; báo lỗi lúc khởi động thay vì lúc người dùng gọi AI lần đầu.</summary>
    public static Uri BaseUrl(IConfiguration configuration) =>
        Uri.TryCreate(configuration["Ai:BaseUrl"], UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri
            : throw new InvalidOperationException("Ai:Client = Http cần Ai:BaseUrl là URL http(s), ví dụ http://localhost:8000/.");

    public static void Configure(HttpClient client, IConfiguration configuration)
    {
        client.BaseAddress = BaseUrl(configuration);
        client.Timeout = TimeSpan.FromSeconds(int.TryParse(configuration["Ai:TimeoutSeconds"], out var s) && s > 0 ? s : 30);
        if (configuration["Ai:ApiKey"] is { Length: > 0 } key)
        {
            client.DefaultRequestHeaders.Add(ApiKeyHeader, key);
        }
    }
}

/// <summary>
/// Bản giả lập, chỉ dùng ở Development (lớp API chặn ở môi trường khác). Chấm điểm mỗi ứng viên bằng số tag trùng sở thích
/// (của cả hai người khi là Couple) và mức giá so với ngân sách, lý do theo mẫu câu. Ghi chú có chứa
/// Ai:Fake:FailKeyword (mặc định "[ai-fail]") thì giả lập dịch vụ AI lỗi; có Ai:Fake:FallbackKeyword (mặc định "[ai-fallback]")
/// thì giả lập gợi ý dự phòng khi mô hình quá tải (fallback_reason "llm_rate_limited"); có "[ai-no-llm]" thì giả lập dự phòng vì
/// chưa có mô hình ngôn ngữ (fallback_reason "llm_unavailable", web không hiện câu báo). Để thử BR-AI-15.
/// </summary>
public sealed class FakeAiClient(IConfiguration configuration) : IAiClient
{
    private string FailKeyword => configuration["Ai:Fake:FailKeyword"] ?? "[ai-fail]";
    private string FallbackKeyword => configuration["Ai:Fake:FallbackKeyword"] ?? "[ai-fallback]";

    /// <summary>Lý do dự phòng giả lập theo ghi chú; null là không dự phòng.</summary>
    private string? FallbackReason(string? note) =>
        note is null ? null
        : note.Contains("[ai-no-llm]", StringComparison.OrdinalIgnoreCase) ? "llm_unavailable"
        : note.Contains(FallbackKeyword, StringComparison.OrdinalIgnoreCase) ? "llm_rate_limited"
        : null;

    public Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct)
    {
        FailIfAsked(request.Note);
        var ranked = Rank(request.Candidates, request.UserInterests, request.PartnerInterests, request.BudgetMax)
            .Take(request.Limit)
            .Select((x, i) => new AiPlaceChoice(x.Place.Id, i + 1, Reason(x.Place, x.Matches, request.PartnerInterests.Count > 0)))
            .ToList();
        var reason = FallbackReason(request.Note);
        return Task.FromResult(new AiPlaceSuggestionResult(ranked, null, reason is not null, reason));
    }

    public Task<AiPlanResult> GeneratePlanAsync(AiPlanRequest request, CancellationToken ct)
    {
        FailIfAsked(request.Note);
        var chosen = Rank(request.Candidates, request.UserInterests, request.PartnerInterests, request.BudgetMax)
            .Take(request.Stops)
            .ToList();
        var stops = chosen
            .Select((x, i) => new AiPlanStop(
                x.Place.Id, i + 1, request.StartTime.AddMinutes(90 * i), Reason(x.Place, x.Matches, request.PartnerInterests.Count > 0)))
            .ToList();
        var title = $"Hẹn hò ngày {request.PlanDate:dd/MM/yyyy}";
        var reason = FallbackReason(request.Note);
        return Task.FromResult(new AiPlanResult(title, stops, null, reason is not null, reason));
    }

    private void FailIfAsked(string? note)
    {
        if (note is not null && note.Contains(FailKeyword, StringComparison.OrdinalIgnoreCase))
        {
            throw new AiServiceException("AI giả lập lỗi theo yêu cầu.");
        }
    }

    private static IEnumerable<(AiCandidatePlace Place, IReadOnlyList<string> Matches)> Rank(
        IReadOnlyList<AiCandidatePlace> candidates, IReadOnlyList<string> mine, IReadOnlyList<string> partner, int? budget)
    {
        var interests = mine.Concat(partner).Select(i => i.ToLowerInvariant()).ToHashSet();
        return candidates
            .Select(c =>
            {
                var matches = c.Tags.Concat([c.Category]).Where(t => interests.Contains(t.ToLowerInvariant())).Distinct().ToList();
                var withinBudget = budget is null || c.PriceMin is null || c.PriceMin <= budget;
                return (Place: c, Matches: (IReadOnlyList<string>)matches, Score: matches.Count * 10 + (withinBudget ? 5 : 0));
            })
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Place.Name)
            .Select(x => (x.Place, x.Matches));
    }

    private static string Reason(AiCandidatePlace place, IReadOnlyList<string> matches, bool couple) =>
        matches.Count > 0
            ? $"{place.Name} hợp với sở thích {(couple ? "của hai bạn" : "của bạn")}: {string.Join(", ", matches)}."
            : $"{place.Name} là {place.Category.ToLowerInvariant()} trong khu vực bạn chọn.";
}
