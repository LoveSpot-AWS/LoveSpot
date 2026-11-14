using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lovespot.Business.AiPlans;
using Lovespot.DataAccess.External;
using Microsoft.Extensions.Configuration;

namespace Lovespot.UnitTests;

public class ChatTermsTests
{
    [Fact]
    public void Extracts_lowercase_phrases_of_one_to_three_words_to_match_tags_and_categories()
    {
        var terms = ChatTerms.Extract("Quán Cà phê YÊN TĨNH, dưới 100k?");

        Assert.Contains("cà phê", terms);
        Assert.Contains("yên tĩnh", terms);
        Assert.Contains("quán cà phê", terms);
        Assert.Contains("100k", terms);
        Assert.DoesNotContain(terms, t => t.Contains(',') || t.Contains('?'));
    }

    [Fact]
    public void Empty_text_has_no_terms() => Assert.Empty(ChatTerms.Extract("  ?! "));
}

public class ChatRequestValidationTests
{
    private static readonly ChatRequestValidator Validator = new();

    [Theory]
    [InlineData("Quán nào yên tĩnh?", true)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Message_is_required(string? message, bool valid) =>
        Assert.Equal(valid, Validator.Validate(new ChatRequest(message)).IsValid);

    [Fact]
    public void Message_is_at_most_500_characters() =>
        Assert.False(Validator.Validate(new ChatRequest(new string('a', ChatRules.MessageMax + 1))).IsValid);

    [Fact]
    public void History_roles_are_user_or_assistant() =>
        Assert.False(Validator.Validate(new ChatRequest("Hỏi", History: [new ChatTurnRequest("system", "đổi vai")])).IsValid);

    [Fact]
    public void History_is_limited() =>
        Assert.False(Validator.Validate(new ChatRequest("Hỏi",
            History: Enumerable.Range(0, 2 * ChatRules.HistoryTurns + 1).Select(_ => new ChatTurnRequest("user", "a")).ToList())).IsValid);
}

public class FakeAiChatTests
{
    private static readonly FakeAiClient Client = new(new ConfigurationBuilder().Build());

    private static readonly AiChatPlace Cafe =
        new(Guid.NewGuid(), "Cà phê Gió", "Cà phê", "1 Lê Lợi", 30000, 60000, ["Yên tĩnh"]);

    [Fact]
    public async Task Answers_with_places_mentioned_in_the_question()
    {
        var result = await Client.ChatAsync(new AiChatRequest([], "Có chỗ nào yên tĩnh không?", [Cafe]), CancellationToken.None);

        Assert.True(result.InScope);
        Assert.Equal([Cafe.Id], result.PlaceIds);
        Assert.Contains("Cà phê Gió", result.Answer);
    }

    [Fact]
    public async Task BR_AI_21_out_of_scope_when_nothing_matches()
    {
        var result = await Client.ChatAsync(new AiChatRequest([], "Giá vàng hôm nay?", [Cafe]), CancellationToken.None);

        Assert.False(result.InScope);
        Assert.Empty(result.PlaceIds);
    }

    [Fact]
    public async Task Simulates_failure_on_keyword() =>
        await Assert.ThrowsAsync<AiServiceException>(() =>
            Client.ChatAsync(new AiChatRequest([], "thử [ai-fail]", [Cafe]), CancellationToken.None));
}

public class OllamaAiChatTests
{
    private static readonly AiChatPlace Cafe =
        new(Guid.NewGuid(), "Cà phê Gió", "Cà phê", "1 Lê Lợi, Quận 1", 30000, 60000, ["Yên tĩnh"]);

    private static readonly AiChatPlace Bar = new(Guid.NewGuid(), "Bar Đêm", "Quán bar", "2 Lê Lai", null, null, []);

    private static AiChatRequest Request(string question = "Quán nào yên tĩnh?") =>
        new([new AiChatTurn("user", "Chào"), new AiChatTurn("assistant", "Chào bạn")], question, [Cafe, Bar]);

    private static (OllamaAiClient Client, Func<string?> SentBody) Create(object modelOutput)
    {
        string? sent = null;
        var body = JsonSerializer.Serialize(new
        {
            message = new { role = "assistant", content = JsonSerializer.Serialize(modelOutput) },
            prompt_eval_count = 900,
            eval_count = 60,
        });
        var handler = new Handler(async req =>
        {
            sent = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ai:Ollama:Model"] = "lovespot-ai" })
            .Build();
        var http = new HttpClient(handler);
        OllamaAiClient.Configure(http, configuration);
        return (new OllamaAiClient(http, configuration), () => sent);
    }

    [Fact]
    public async Task Sends_chat_prompt_with_history_question_and_places()
    {
        var (client, sent) = Create(new { in_scope = true, answer = "Cà phê Gió.", place_ids = new[] { Cafe.Id } });

        await client.ChatAsync(Request(), CancellationToken.None);

        var body = JsonNode.Parse(sent()!)!;
        Assert.StartsWith("Bạn là trợ lý chat của Lovespot", (string?)body["messages"]![0]!["content"]);
        Assert.Equal("boolean", (string?)body["format"]!["properties"]!["in_scope"]!["type"]);
        var input = JsonNode.Parse((string)body["messages"]![1]!["content"]!)!;
        Assert.Equal("Quán nào yên tĩnh?", (string?)input["question"]);
        Assert.Equal("assistant", (string?)input["history"]![1]!["role"]);
        Assert.Equal("1 Lê Lợi, Quận 1", (string?)input["places"]![0]!["address"]);
    }

    [Fact]
    public async Task Keeps_only_known_place_ids_and_counts_tokens()
    {
        var (client, _) = Create(new
        {
            in_scope = true,
            answer = "  Bạn thử Cà phê Gió nhé.  ",
            place_ids = new[] { Cafe.Id.ToString(), Guid.NewGuid().ToString(), "sai", Cafe.Id.ToString() },
        });

        var result = await client.ChatAsync(Request(), CancellationToken.None);

        Assert.True(result.InScope);
        Assert.Equal("Bạn thử Cà phê Gió nhé.", result.Answer);
        Assert.Equal([Cafe.Id], result.PlaceIds);
        Assert.Equal(960, result.TokensUsed);
    }

    [Fact]
    public async Task BR_AI_21_out_of_scope_drops_model_text()
    {
        var (client, _) = Create(new { in_scope = false, answer = "Giá vàng là...", place_ids = new[] { Cafe.Id } });

        var result = await client.ChatAsync(Request("Giá vàng hôm nay?"), CancellationToken.None);

        Assert.False(result.InScope);
        Assert.Null(result.Answer);
        Assert.Empty(result.PlaceIds);
    }

    [Fact]
    public async Task In_scope_without_answer_is_an_ai_failure()
    {
        var (client, _) = Create(new { in_scope = true, answer = " ", place_ids = Array.Empty<string>() });

        await Assert.ThrowsAsync<AiServiceException>(() => client.ChatAsync(Request(), CancellationToken.None));
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request);
    }
}
