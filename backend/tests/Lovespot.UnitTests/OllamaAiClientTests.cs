using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lovespot.DataAccess.External;
using Microsoft.Extensions.Configuration;

namespace Lovespot.UnitTests;

public class OllamaAiClientTests
{
    private static readonly AiCandidatePlace Cafe = new(Guid.NewGuid(), "Cà phê Gió", "Cà phê", 30000, 60000, 10.701m, 106.7m, ["Yên tĩnh"]);
    private static readonly AiCandidatePlace Cinema = new(Guid.NewGuid(), "Rạp Sao", "Giải trí", 90000, null, 10.702m, 106.7m, ["Xem phim"]);
    private static readonly AiCandidatePlace Bar = new(Guid.NewGuid(), "Bar Đêm", "Quán bar", 150000, 300000, 10.703m, 106.7m, []);

    private static AiPlaceSuggestionRequest Suggestion(int limit = 5) =>
        new(["Cà phê"], ["Xem phim"], 100000, "muốn chỗ yên tĩnh", limit, [Cafe, Cinema, Bar]);

    private static AiPlanRequest Plan(int stops = 2) =>
        new(new DateOnly(2030, 1, 1), new TimeOnly(18, 0), stops, ["Cà phê"], [], null, null, [Cafe, Cinema, Bar]);

    /// <summary>Trả lời như Ollama: nội dung model là chuỗi JSON trong message.content.</summary>
    private static (OllamaAiClient Client, StubHandler Handler) Create(object? modelOutput, HttpStatusCode status = HttpStatusCode.OK)
    {
        var content = modelOutput as string ?? JsonSerializer.Serialize(modelOutput);
        var body = JsonSerializer.Serialize(new
        {
            model = "lovespot-ai",
            message = new { role = "assistant", content },
            done = true,
            prompt_eval_count = 700,
            eval_count = 112,
        });
        var handler = new StubHandler(status, body);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ai:Ollama:Model"] = "lovespot-ai" })
            .Build();
        var http = new HttpClient(handler);
        OllamaAiClient.Configure(http, configuration);
        return (new OllamaAiClient(http, configuration), handler);
    }

    [Fact]
    public async Task Sends_contract_json_with_system_prompt_and_output_schema()
    {
        var (client, handler) = Create(new { places = new[] { new { place_id = Cafe.Id, rank = 1, reason = "Yên tĩnh." } } });

        await client.SuggestPlacesAsync(Suggestion(), CancellationToken.None);

        Assert.Equal("http://localhost:11434/api/chat", handler.RequestUri?.ToString());
        var sent = JsonNode.Parse(handler.RequestBody!)!;
        Assert.Equal("lovespot-ai", (string?)sent["model"]);
        Assert.False((bool)sent["stream"]!);
        Assert.Null(sent["think"]); // Không cấu hình Ai:Ollama:Think thì không gửi.
        Assert.Equal("object", (string?)sent["format"]!["type"]);
        Assert.StartsWith("Bạn là bộ máy gợi ý địa điểm hẹn hò của Lovespot.", (string?)sent["messages"]![0]!["content"]);

        // Tin nhắn người dùng là JSON đúng hợp đồng couple-ai-api (snake_case).
        var input = JsonNode.Parse((string)sent["messages"]![1]!["content"]!)!;
        Assert.Equal(100000, (int)input["budget_max"]!);
        Assert.Equal(3, input["candidates"]!.AsArray().Count);
        Assert.Equal(Cafe.Id.ToString(), (string?)input["candidates"]![0]!["id"]);
    }

    [Fact]
    public async Task Keeps_only_candidate_ids_renumbers_ranks_and_counts_tokens()
    {
        var (client, _) = Create(new
        {
            places = new object[]
            {
                new { place_id = Guid.NewGuid(), rank = 1, reason = "Quán không có trong danh sách." },
                new { place_id = "không-phải-uuid", rank = 2, reason = "Sai id." },
                new { place_id = Cinema.Id, rank = 3, reason = "  Hợp sở thích xem phim.  " },
                new { place_id = Cinema.Id, rank = 4, reason = "Trùng." },
                new { place_id = Cafe.Id, rank = 5, reason = "Yên tĩnh, hợp cà phê." },
                new { place_id = Bar.Id, rank = 6, reason = "" },
            },
        });

        var result = await client.SuggestPlacesAsync(Suggestion(), CancellationToken.None);

        Assert.Equal([Cinema.Id, Cafe.Id], result.Places.Select(p => p.PlaceId));
        Assert.Equal([1, 2], result.Places.Select(p => p.Rank));
        Assert.Equal("Hợp sở thích xem phim.", result.Places[0].Reason);
        Assert.Equal(812, result.TokensUsed);
    }

    [Fact]
    public async Task Returns_no_more_than_limit()
    {
        var (client, _) = Create(new
        {
            places = new[]
            {
                new { place_id = Cafe.Id, rank = 1, reason = "A." },
                new { place_id = Cinema.Id, rank = 2, reason = "B." },
            },
        });

        var result = await client.SuggestPlacesAsync(Suggestion(limit: 1), CancellationToken.None);

        Assert.Equal([Cafe.Id], result.Places.Select(p => p.PlaceId));
    }

    [Fact]
    public async Task No_valid_place_is_an_ai_failure() =>
        await Assert.ThrowsAsync<AiServiceException>(() => Create(new
        {
            places = new[] { new { place_id = Guid.NewGuid(), rank = 1, reason = "Bịa." } },
        }).Client.SuggestPlacesAsync(Suggestion(), CancellationToken.None));

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "không phải JSON")]
    [InlineData(HttpStatusCode.OK, "")]
    public async Task Ollama_errors_and_bad_output_are_ai_failures(HttpStatusCode status, string modelOutput) =>
        await Assert.ThrowsAsync<AiServiceException>(() =>
            Create(modelOutput, status).Client.SuggestPlacesAsync(Suggestion(), CancellationToken.None));

    [Fact]
    public async Task Builds_plan_with_ascending_times()
    {
        var (client, _) = Create(new
        {
            title = "  Tối cà phê và xem phim  ",
            stops = new[]
            {
                new { place_id = Cinema.Id, order = 2, start_time = "19:30:00", reason = "Xem phim." },
                new { place_id = Cafe.Id, order = 1, start_time = "18:00:00", reason = "Cà phê trước." },
                new { place_id = Bar.Id, order = 3, start_time = "21:00:00", reason = "Thừa chặng." },
            },
        });

        var result = await client.GeneratePlanAsync(Plan(stops: 2), CancellationToken.None);

        Assert.Equal("Tối cà phê và xem phim", result.Title);
        Assert.Equal([Cafe.Id, Cinema.Id], result.Stops.Select(s => s.PlaceId));
        Assert.Equal([1, 2], result.Stops.Select(s => s.Order));
        Assert.Equal([new TimeOnly(18, 0), new TimeOnly(19, 30)], result.Stops.Select(s => s.StartTime));
    }

    [Theory]
    [InlineData("18:00:00", "18:00:00")]
    [InlineData("19:00:00", "18:30:00")]
    [InlineData("17:00:00", "18:30:00")]
    [InlineData("18:00", "19:30:00")]
    public async Task Plan_times_must_start_at_or_after_start_time_and_increase(string first, string second) =>
        await Assert.ThrowsAsync<AiServiceException>(() => Create(new
        {
            title = "Plan",
            stops = new[]
            {
                new { place_id = Cafe.Id, order = 1, start_time = first, reason = "A." },
                new { place_id = Cinema.Id, order = 2, start_time = second, reason = "B." },
            },
        }).Client.GeneratePlanAsync(Plan(), CancellationToken.None));

    [Fact]
    public async Task Plan_without_title_is_an_ai_failure() =>
        await Assert.ThrowsAsync<AiServiceException>(() => Create(new
        {
            title = " ",
            stops = new[] { new { place_id = Cafe.Id, order = 1, start_time = "18:00:00", reason = "A." } },
        }).Client.GeneratePlanAsync(Plan(), CancellationToken.None));

    [Fact]
    public void Base_url_defaults_to_local_ollama_and_gets_trailing_slash()
    {
        var http = new HttpClient();
        OllamaAiClient.Configure(http, new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ai:Ollama:BaseUrl"] = "http://ai-box:11434" })
            .Build());

        Assert.Equal("http://ai-box:11434/", http.BaseAddress?.ToString());
        Assert.Equal(TimeSpan.FromSeconds(60), http.Timeout);
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            RequestUri = request.RequestUri;
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
