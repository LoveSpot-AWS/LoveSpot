using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// AiPlans gọi AI_service (FastAPI) qua HttpAiClient, với một AI_service giả trong tiến trình: khóa nội bộ X-Api-Key, JSON snake_case
/// đúng contract, loại place_id ngoài danh sách ứng viên, AI lỗi hoặc hết thời gian thì 503 AI_UNAVAILABLE và không trừ lượt (BR-AI-15).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AiHttpClientTests(ApiFixture fixture) : IDisposable
{
    private readonly AiHttpApiFactory _factory = new();
    private readonly ApiClient _api = new(fixture);

    public void Dispose() => _factory.Dispose();

    private static readonly object Area = new { minLat = 10.69, maxLat = 10.71, minLng = 106.69, maxLng = 106.71 };

    private async Task<Res> Post(string path, Who who, object body)
    {
        using var client = _factory.CreateClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        req.Headers.Authorization = new("Bearer", who.Token);
        using var resp = await client.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        return new Res((int)resp.StatusCode, string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<int> Used(Who who) => (await _api.Get("/api/ai/quota", who.Token)).Ok()["used"].GetInt32();

    private static IReadOnlyList<string> CandidateIds(AiCall call) =>
        call.Body.GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("id").GetString()!).ToList();

    private async Task<Who> MemberWithPlaces(string name)
    {
        var m = await _api.Member(name);
        await _api.Place(m, $"Quán AI {name} 1");
        await _api.Place(m, $"Quán AI {name} 2");
        return m;
    }

    [Fact]
    public async Task Suggestions_send_key_and_contract_and_drop_place_ids_outside_candidates()
    {
        var m = await MemberWithPlaces("aihttp-ok");
        var before = await Used(m);
        _factory.Ai.Respond = (call, _) =>
        {
            var ids = CandidateIds(call);
            return Task.FromResult(FakeAiService.Json(new
            {
                request_id = "r1",
                ai_provider = "topsis_fallback",
                places = new object[]
                {
                    new { place_id = Guid.NewGuid().ToString(), rank = 1, reason = "Quán lạ" },
                    new { place_id = ids[0], rank = 2, reason = "Lý do A" },
                    new { place_id = ids[1], rank = 3, reason = "Lý do B" },
                },
                tokens_used = (int?)null,
            }));
        };

        var r = (await Post("/api/ai/place-suggestions", m, new { area = Area, limit = 5, note = "yên tĩnh" })).Ok();

        var call = Assert.Single(_factory.Ai.Calls);
        Assert.Equal(("/v1/place-suggestions", AiHttpApiFactory.ApiKey), (call.Path, call.ApiKey));
        foreach (var key in new[] { "user_interests", "partner_interests", "budget_max", "note", "limit", "candidates" })
        {
            Assert.True(call.Body.TryGetProperty(key, out _), key);
        }

        var first = call.Body.GetProperty("candidates")[0];
        foreach (var key in new[] { "id", "name", "category", "price_min", "price_max", "lat", "lng", "tags" })
        {
            Assert.True(first.TryGetProperty(key, out _), key);
        }

        var ids = CandidateIds(call);
        var places = r["places"].EnumerateArray().ToList();
        Assert.Equal([ids[0], ids[1]], places.Select(p => p.GetProperty("place").GetProperty("id").GetString()));
        Assert.Equal(["Lý do A", "Lý do B"], places.Select(p => p.GetProperty("reason").GetString()));
        Assert.Equal(before + 1, await Used(m));
    }

    [Fact]
    public async Task All_place_ids_outside_candidates_is_ai_unavailable_without_using_quota()
    {
        var m = await MemberWithPlaces("aihttp-foreign");
        var before = await Used(m);
        _factory.Ai.Respond = (_, _) => Task.FromResult(FakeAiService.Json(new
        {
            places = new[] { new { place_id = Guid.NewGuid().ToString(), rank = 1, reason = "x" } },
        }));

        (await Post("/api/ai/place-suggestions", m, new { area = Area })).Fails(503, "AI_UNAVAILABLE");

        Assert.Equal(before, await Used(m));
        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from ai_requests where user_id = @u and response is null", ("u", m.Id)));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task Ai_service_error_status_is_ai_unavailable_without_using_quota(HttpStatusCode status)
    {
        var m = await MemberWithPlaces($"aihttp-{(int)status}");
        var before = await Used(m);
        _factory.Ai.Respond = (_, _) => Task.FromResult(FakeAiService.Json(new { detail = "lỗi" }, status));

        (await Post("/api/ai/place-suggestions", m, new { area = Area })).Fails(503, "AI_UNAVAILABLE");

        Assert.Equal(before, await Used(m));
    }

    [Fact]
    public async Task Ai_service_timeout_is_ai_unavailable_without_using_quota()
    {
        var m = await MemberWithPlaces("aihttp-timeout");
        var before = await Used(m);
        _factory.Ai.Respond = async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(AiHttpApiFactory.TimeoutSeconds + 3), ct);
            return FakeAiService.Json(new { places = Array.Empty<object>() });
        };

        var started = DateTime.UtcNow;
        (await Post("/api/ai/place-suggestions", m, new { area = Area })).Fails(503, "AI_UNAVAILABLE");

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(AiHttpApiFactory.TimeoutSeconds + 2), "Không dừng theo Ai:TimeoutSeconds.");
        Assert.Equal(before, await Used(m));
    }

    [Fact]
    public async Task Ai_service_invalid_json_is_ai_unavailable()
    {
        var m = await MemberWithPlaces("aihttp-json");
        _factory.Ai.Respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>không phải JSON</html>", System.Text.Encoding.UTF8, "text/html"),
        });

        (await Post("/api/ai/place-suggestions", m, new { area = Area })).Fails(503, "AI_UNAVAILABLE");
    }

    /// <summary>Tạo plan: gửi plan_date, start_time, stops; nhận start_time "HH:mm" của FastAPI; chặng ngoài danh sách bị loại.</summary>
    [Fact]
    public async Task Plan_sends_date_and_time_and_keeps_only_candidate_stops()
    {
        var m = await MemberWithPlaces("aihttp-plan");
        var date = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd");
        _factory.Ai.Respond = (call, _) =>
        {
            var ids = CandidateIds(call);
            return Task.FromResult(FakeAiService.Json(new
            {
                request_id = "p1",
                title = "Hẹn hò tối nay",
                plan_date = date,
                total_stops = 3,
                stops = new object[]
                {
                    new { stop_order = 1, order = 1, place_id = ids[0], start_time = "19:00", scheduled_start_time = "19:00", reason = "Ăn tối" },
                    new { stop_order = 2, order = 2, place_id = Guid.NewGuid().ToString(), start_time = "20:45", scheduled_start_time = "20:45", reason = "Lạ" },
                    new { stop_order = 3, order = 3, place_id = ids[1], start_time = "21:30", scheduled_start_time = "21:30", reason = "Cà phê" },
                },
                tokens_used = (int?)null,
            }));
        };

        var r = (await Post("/api/ai/plans", m, new { area = Area, planDate = date, stops = 2, startTime = "19:00" })).Ok();

        var call = Assert.Single(_factory.Ai.Calls);
        Assert.Equal("/v1/date-plans", call.Path);
        Assert.Equal((date, "19:00:00", 2), (call.Body.GetProperty("plan_date").GetString(), call.Body.GetProperty("start_time").GetString(),
            call.Body.GetProperty("stops").GetInt32()));
        var items = r["items"].EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal(["19:00:00", "21:30:00"], items.Select(i => i.GetProperty("startTime").GetString()));
        Assert.Equal("Hẹn hò tối nay", r["title"].GetString());
    }
}
