using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

namespace Lovespot.DataAccess.External;

// Hợp đồng với couple-ai-api: docs/couple-ai-api-contract.md. Backend lọc sẵn địa điểm ứng viên, dịch vụ AI chỉ chọn,
// xếp thứ tự, gợi ý giờ và viết lý do. Đếm lượt, lưu ai_requests là việc của lớp Business (BR-AI-02, BR-AI-05).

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

public sealed record AiPlaceChoice(Guid PlaceId, int Rank, string Reason);

public sealed record AiPlaceSuggestionResult(IReadOnlyList<AiPlaceChoice> Places, int? TokensUsed);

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

public sealed record AiPlanStop(Guid PlaceId, int Order, TimeOnly StartTime, string Reason);

public sealed record AiPlanResult(string Title, IReadOnlyList<AiPlanStop> Stops, int? TokensUsed);

/// <summary>Một địa điểm gửi cho trợ lý chat (BR-AI-20): chỉ các trường trợ lý được phép dùng để trả lời.</summary>
public sealed record AiChatPlace(
    Guid Id, string Name, string Category, string Address, int? PriceMin, int? PriceMax, IReadOnlyList<string> Tags);

/// <param name="Role">"user" hoặc "assistant".</param>
public sealed record AiChatTurn(string Role, string Content);

/// <param name="History">Các tin trước trong cuộc trò chuyện, cũ đến mới.</param>
/// <param name="Places">Địa điểm Lovespot liên quan câu hỏi; trợ lý chỉ được dùng dữ liệu này.</param>
public sealed record AiChatRequest(IReadOnlyList<AiChatTurn> History, string Question, IReadOnlyList<AiChatPlace> Places);

/// <param name="InScope">false: câu hỏi ngoài phạm vi hoặc dữ liệu không có thông tin (BR-AI-21).</param>
/// <param name="PlaceIds">Địa điểm câu trả lời nhắc tới, chỉ gồm id trong <see cref="AiChatRequest.Places"/>.</param>
public sealed record AiChatResult(bool InScope, string? Answer, IReadOnlyList<Guid> PlaceIds, int? TokensUsed);

/// <summary>Dịch vụ AI không trả được kết quả (lỗi mạng, hết thời gian, trả lỗi, dữ liệu sai).</summary>
public sealed class AiServiceException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Gọi couple-ai-api. Lỗi gì cũng ném <see cref="AiServiceException"/>.</summary>
public interface IAiClient
{
    Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct);

    Task<AiPlanResult> GeneratePlanAsync(AiPlanRequest request, CancellationToken ct);

    /// <summary>Trợ lý chat (BR-AI-20, BR-AI-21).</summary>
    Task<AiChatResult> ChatAsync(AiChatRequest request, CancellationToken ct);
}

/// <summary>Chưa cấu hình dịch vụ AI: mọi lần gọi báo lỗi (Business trả AI_UNAVAILABLE, không tính lượt).</summary>
public sealed class NotConfiguredAiClient : IAiClient
{
    public Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct) =>
        throw new AiServiceException("Chưa cấu hình dịch vụ AI.");

    public Task<AiPlanResult> GeneratePlanAsync(AiPlanRequest request, CancellationToken ct) =>
        throw new AiServiceException("Chưa cấu hình dịch vụ AI.");

    public Task<AiChatResult> ChatAsync(AiChatRequest request, CancellationToken ct) =>
        throw new AiServiceException("Chưa cấu hình dịch vụ AI.");
}

/// <summary>
/// Gọi couple-ai-api qua HTTP theo docs/couple-ai-api-contract.md. Cấu hình: Ai:BaseUrl, Ai:ApiKey (header X-Api-Key),
/// Ai:TimeoutSeconds (mặc định 30).
/// </summary>
public sealed class HttpAiClient(HttpClient http) : IAiClient
{
    public const string HttpClientName = "couple-ai-api";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct) =>
        PostAsync<AiPlaceSuggestionRequest, AiPlaceSuggestionResult>("v1/place-suggestions", request, ct);

    public Task<AiPlanResult> GeneratePlanAsync(AiPlanRequest request, CancellationToken ct) =>
        PostAsync<AiPlanRequest, AiPlanResult>("v1/date-plans", request, ct);

    /// <summary>Hợp đồng couple-ai-api chưa có trợ lý chat (mục 8): dùng Ai:Client = Ollama.</summary>
    public Task<AiChatResult> ChatAsync(AiChatRequest request, CancellationToken ct) =>
        throw new AiServiceException("couple-ai-api chưa hỗ trợ trợ lý chat.");

    private async Task<TOut> PostAsync<TIn, TOut>(string path, TIn body, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(path, body, Json, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiServiceException($"couple-ai-api trả {(int)response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<TOut>(Json, ct)
                ?? throw new AiServiceException("couple-ai-api trả nội dung rỗng.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException
                                   && !ct.IsCancellationRequested)
        {
            throw new AiServiceException("Không gọi được couple-ai-api.", ex);
        }
    }

    public static void Configure(HttpClient client, IConfiguration configuration)
    {
        client.BaseAddress = new Uri(configuration["Ai:BaseUrl"]
            ?? throw new InvalidOperationException("Thiếu Ai:BaseUrl."));
        client.Timeout = TimeSpan.FromSeconds(int.TryParse(configuration["Ai:TimeoutSeconds"], out var s) ? s : 30);
        if (configuration["Ai:ApiKey"] is { Length: > 0 } key)
        {
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        }
    }
}

/// <summary>
/// Bản giả lập, chỉ dùng ở Development (lớp API chặn ở môi trường khác). Chấm điểm mỗi ứng viên bằng số tag trùng sở thích
/// (của cả hai người khi là Couple) và mức giá so với ngân sách, lý do theo mẫu câu. Ghi chú có chứa
/// Ai:Fake:FailKeyword (mặc định "[ai-fail]") thì giả lập dịch vụ AI lỗi, để thử BR-AI-15.
/// </summary>
public sealed class FakeAiClient(IConfiguration configuration) : IAiClient
{
    private string FailKeyword => configuration["Ai:Fake:FailKeyword"] ?? "[ai-fail]";

    public Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct)
    {
        FailIfAsked(request.Note);
        var ranked = Rank(request.Candidates, request.UserInterests, request.PartnerInterests, request.BudgetMax)
            .Take(request.Limit)
            .Select((x, i) => new AiPlaceChoice(x.Place.Id, i + 1, Reason(x.Place, x.Matches, request.PartnerInterests.Count > 0)))
            .ToList();
        return Task.FromResult(new AiPlaceSuggestionResult(ranked, null));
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
        return Task.FromResult(new AiPlanResult(title, stops, null));
    }

    /// <summary>
    /// Trợ lý giả lập: trong phạm vi khi câu hỏi nhắc tới tên, danh mục hoặc tag của một địa điểm được gửi; trả lời bằng
    /// mẫu câu liệt kê tối đa 3 địa điểm đó. Không khớp gì thì coi là ngoài phạm vi (BR-AI-21).
    /// </summary>
    public Task<AiChatResult> ChatAsync(AiChatRequest request, CancellationToken ct)
    {
        FailIfAsked(request.Question);
        var question = request.Question.ToLowerInvariant();
        var matched = request.Places
            .Where(p => new[] { p.Name, p.Category }.Concat(p.Tags).Any(k => question.Contains(k.ToLowerInvariant())))
            .Take(3)
            .ToList();
        if (matched.Count == 0)
        {
            return Task.FromResult(new AiChatResult(false, null, [], null));
        }

        var lines = matched.Select(p => $"- {p.Name} ({p.Category}{(p.PriceMin is { } min ? $", từ {min:N0}đ" : "")}), {p.Address}");
        var answer = "Theo dữ liệu Lovespot, bạn có thể xem:\n" + string.Join("\n", lines);
        return Task.FromResult(new AiChatResult(true, answer, matched.Select(p => p.Id).ToList(), null));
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
