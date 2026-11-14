using System.Globalization;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

namespace Lovespot.DataAccess.External;

/// <summary>
/// Gọi model chạy nội bộ qua Ollama (POST api/chat), không gửi dữ liệu ra dịch vụ bên ngoài. Đầu vào, đầu ra và cách
/// xử lý lỗi giống couple-ai-api (docs/couple-ai-api-contract.md, mục 7). Prompt và JSON schema nằm ở External/Prompts,
/// dùng chung với script huấn luyện trong ai/: sửa prompt thì phải sinh lại dữ liệu và huấn luyện lại.
/// Cấu hình: Ai:Ollama:BaseUrl (mặc định http://localhost:11434/), Ai:Ollama:Model, Ai:Ollama:NumCtx (mặc định 8192),
/// Ai:Ollama:Think (true/false, bỏ trống thì không gửi), Ai:TimeoutSeconds (mặc định 60).
/// </summary>
public sealed class OllamaAiClient(HttpClient http, IConfiguration configuration) : IAiClient
{
    public const string HttpClientName = "ollama";
    public const string DefaultBaseUrl = "http://localhost:11434/";
    private const int MaxTitleLength = 200;
    private const int MaxReasonLength = 500;

    private static readonly Prompt Places = Prompt.Load("place-suggestions");
    private static readonly Prompt Plans = Prompt.Load("date-plans");
    private static readonly Prompt Chat = Prompt.Load("chat");
    private const int MaxAnswerLength = 2000;

    // Đầu vào cho model: JSON hợp đồng nhưng giữ nguyên chữ tiếng Việt (không à), khớp dữ liệu huấn luyện và đỡ tốn token.
    private static readonly JsonSerializerOptions Input = new(HttpAiClient.Json) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task<AiPlaceSuggestionResult> SuggestPlacesAsync(AiPlaceSuggestionRequest request, CancellationToken ct)
    {
        var (output, tokens) = await ChatAsync<PlacesOutput>(Places, request, ct);
        var candidateIds = request.Candidates.Select(c => c.Id).ToHashSet();
        var seen = new HashSet<Guid>();
        var places = new List<AiPlaceChoice>();
        foreach (var p in (output.Places ?? []).OrderBy(p => p.Rank))
        {
            // Chỉ nhận id nằm trong danh sách ứng viên (mục 1 của hợp đồng); model nhỏ có thể chép sai id.
            if (!Guid.TryParse(p.PlaceId, out var id) || !candidateIds.Contains(id) || !seen.Add(id)
                || Clean(p.Reason, MaxReasonLength) is not { } reason)
            {
                continue;
            }

            places.Add(new AiPlaceChoice(id, places.Count + 1, reason));
            if (places.Count == request.Limit)
            {
                break;
            }
        }

        return places.Count == 0
            ? throw new AiServiceException("Model không chọn được địa điểm hợp lệ.")
            : new AiPlaceSuggestionResult(places, tokens);
    }

    public async Task<AiPlanResult> GeneratePlanAsync(AiPlanRequest request, CancellationToken ct)
    {
        var (output, tokens) = await ChatAsync<PlanOutput>(Plans, request, ct);
        var title = Clean(output.Title, MaxTitleLength) ?? throw new AiServiceException("Model không đặt tên plan.");
        var candidateIds = request.Candidates.Select(c => c.Id).ToHashSet();
        var seen = new HashSet<Guid>();
        var stops = new List<AiPlanStop>();
        var previous = (TimeOnly?)null;
        foreach (var s in (output.Stops ?? []).OrderBy(s => s.Order))
        {
            if (!Guid.TryParse(s.PlaceId, out var id) || !candidateIds.Contains(id) || !seen.Add(id)
                || Clean(s.Reason, MaxReasonLength) is not { } reason)
            {
                continue;
            }

            // Hợp đồng mục 4: giờ các chặng tăng dần, chặng đầu không sớm hơn start_time. Sai thì coi là lỗi, không tự sửa giờ.
            if (!TimeOnly.TryParseExact(s.StartTime, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
                || time < request.StartTime || (previous is { } p && time <= p))
            {
                throw new AiServiceException("Model trả giờ chặng không hợp lệ.");
            }

            previous = time;
            stops.Add(new AiPlanStop(id, stops.Count + 1, time, reason));
            if (stops.Count == request.Stops)
            {
                break;
            }
        }

        return stops.Count == 0
            ? throw new AiServiceException("Model không tạo được chặng hợp lệ.")
            : new AiPlanResult(title, stops, tokens);
    }

    /// <summary>
    /// Trợ lý chat (BR-AI-20, BR-AI-21). Model tự đánh dấu ngoài phạm vi; câu từ chối do Business viết, không lấy lời model.
    /// </summary>
    public async Task<AiChatResult> ChatAsync(AiChatRequest request, CancellationToken ct)
    {
        var (output, tokens) = await ChatAsync<ChatOutput>(Chat, request, ct);
        if (!output.InScope)
        {
            return new AiChatResult(false, null, [], tokens);
        }

        var answer = Clean(output.Answer, MaxAnswerLength) ?? throw new AiServiceException("Model trả lời rỗng.");
        var placeIds = request.Places.Select(p => p.Id).ToHashSet();
        var mentioned = (output.PlaceIds ?? [])
            .Select(id => Guid.TryParse(id, out var g) ? g : Guid.Empty)
            .Where(placeIds.Contains)
            .Distinct()
            .Take(5)
            .ToList();
        return new AiChatResult(true, answer, mentioned, tokens);
    }

    private async Task<(T Output, int? Tokens)> ChatAsync<T>(Prompt prompt, object input, CancellationToken ct)
    {
        var body = new ChatRequest(
            Model: configuration["Ai:Ollama:Model"] ?? throw new InvalidOperationException("Thiếu Ai:Ollama:Model."),
            Messages:
            [
                new ChatMessage("system", prompt.System),
                // Đầu vào đúng JSON của hợp đồng couple-ai-api (snake_case), cũng là dạng dùng khi huấn luyện.
                new ChatMessage("user", JsonSerializer.Serialize(input, input.GetType(), Input)),
            ],
            Format: prompt.Schema,
            Options: new ChatOptions(Temperature: 0.2, NumCtx: int.TryParse(configuration["Ai:Ollama:NumCtx"], out var n) ? n : 8192),
            // Model có chế độ suy nghĩ (qwen3) chậm hơn nhiều; đặt Ai:Ollama:Think = false để tắt. Model không hỗ trợ thì bỏ trống.
            Think: bool.TryParse(configuration["Ai:Ollama:Think"], out var think) ? think : null);
        try
        {
            using var response = await http.PostAsJsonAsync("api/chat", body, Wire, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiServiceException($"Ollama trả {(int)response.StatusCode}.");
            }

            var chat = await response.Content.ReadFromJsonAsync<ChatResponse>(Wire, ct);
            if (chat?.Message?.Content is not { } content || string.IsNullOrWhiteSpace(content))
            {
                throw new AiServiceException("Ollama trả nội dung rỗng.");
            }

            var output = JsonSerializer.Deserialize<T>(content, Wire)
                ?? throw new AiServiceException("Model trả JSON rỗng.");
            return (output, chat.PromptEvalCount + chat.EvalCount);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException
                                   && !ct.IsCancellationRequested)
        {
            throw new AiServiceException("Không gọi được model qua Ollama.", ex);
        }
    }

    private static string? Clean(string? text, int max)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length <= max ? trimmed : trimmed[..max].TrimEnd();
    }

    public static void Configure(HttpClient client, IConfiguration configuration)
    {
        var baseUrl = configuration["Ai:Ollama:BaseUrl"] is { Length: > 0 } url ? url : DefaultBaseUrl;
        client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
        client.Timeout = TimeSpan.FromSeconds(int.TryParse(configuration["Ai:TimeoutSeconds"], out var s) ? s : 60);
    }

    /// <summary>Prompt hệ thống và JSON schema đầu ra, nhúng từ External/Prompts (xem Lovespot.DataAccess.csproj).</summary>
    internal sealed record Prompt(string System, JsonElement Schema)
    {
        public static Prompt Load(string name) =>
            new(Read($"{name}.txt").Trim(), JsonDocument.Parse(Read($"{name}.schema.json")).RootElement.Clone());

        private static string Read(string file)
        {
            using var stream = typeof(OllamaAiClient).Assembly.GetManifestResourceStream($"Lovespot.Prompts.{file}")
                ?? throw new InvalidOperationException($"Thiếu prompt nhúng {file}.");
            using var reader = new StreamReader(stream);
            // Cùng xuống dòng LF với script huấn luyện, dù git checkout ra CRLF.
            return reader.ReadToEnd().Replace("\r\n", "\n");
        }
    }

    private sealed record ChatRequest(
        string Model,
        IReadOnlyList<ChatMessage> Messages,
        JsonElement Format,
        ChatOptions Options,
        bool? Think,
        bool Stream = false,
        string KeepAlive = "30m");

    private sealed record ChatMessage(string Role, string Content);

    private sealed record ChatOptions(double Temperature, int NumCtx);

    private sealed record ChatResponse(ChatMessage? Message, int? PromptEvalCount, int? EvalCount);

    private sealed record PlacesOutput(IReadOnlyList<PlaceOutput>? Places);

    private sealed record PlaceOutput(string? PlaceId, int Rank, string? Reason);

    private sealed record PlanOutput(string? Title, IReadOnlyList<StopOutput>? Stops);

    private sealed record StopOutput(string? PlaceId, int Order, string? StartTime, string? Reason);

    private sealed record ChatOutput(bool InScope, string? Answer, IReadOnlyList<string>? PlaceIds);
}
