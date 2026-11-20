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
        // AI_service bản cũ không gửi "fallback": coi là false, lần gọi có kết quả nên trừ lượt (BR-AI-15).
        Assert.False(r["fallback"].GetBoolean());
        Assert.Equal(before + 1, await Used(m));
    }

    /// <summary>
    /// BR-AI-15: mô hình ngôn ngữ quá tải hoặc hết hạn mức, AI_service trả gợi ý dự phòng kèm "fallback": true. Backend vẫn trả kết
    /// quả (200, fallback = true), lưu ai_requests kèm cờ dự phòng (BR-AI-05) và không tính lượt.
    /// </summary>
    [Fact]
    public async Task Suggestions_fallback_returns_result_without_using_quota()
    {
        var m = await MemberWithPlaces("aihttp-fallback");
        var before = await Used(m);
        _factory.Ai.Respond = (call, _) =>
        {
            var ids = CandidateIds(call);
            return Task.FromResult(FakeAiService.Json(new
            {
                ai_provider = "topsis_fallback",
                fallback = true,
                fallback_reason = "openrouter_429",
                places = new object[] { new { place_id = ids[0], rank = 1, reason = "Lý do dự phòng" } },
            }));
        };

        var r = (await Post("/api/ai/place-suggestions", m, new { area = Area, limit = 5 })).Ok();

        Assert.True(r["fallback"].GetBoolean());
        Assert.Equal("Lý do dự phòng", Assert.Single(r["places"].EnumerateArray()).GetProperty("reason").GetString());
        Assert.Equal(before, await Used(m));
        Assert.Equal(before, r["quota"].GetProperty("used").GetInt32());
        var stored = await StoredResponse(Guid.Parse(r["requestId"].GetString()!));
        Assert.True(stored.GetProperty("fallback").GetBoolean());
        Assert.Equal("openrouter_429", stored.GetProperty("fallback_reason").GetString());
    }

    [Fact]
    public async Task Plan_fallback_returns_result_without_using_quota()
    {
        var m = await MemberWithPlaces("aihttp-plan-fallback");
        var before = await Used(m);
        var date = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd");
        _factory.Ai.Respond = (call, _) =>
        {
            var ids = CandidateIds(call);
            return Task.FromResult(FakeAiService.Json(new
            {
                title = "Lịch trình dự phòng",
                fallback = true,
                fallback_reason = "llm_timeout",
                stops = new object[]
                {
                    new { order = 1, place_id = ids[0], start_time = "18:00", reason = "Chặng 1" },
                    new { order = 2, place_id = ids[1], start_time = "19:30", reason = "Chặng 2" },
                },
            }));
        };

        var r = (await Post("/api/ai/plans", m, new { area = Area, planDate = date, stops = 2 })).Ok();

        Assert.True(r["fallback"].GetBoolean());
        Assert.Equal(2, r["items"].GetArrayLength());
        Assert.Equal(before, await Used(m));
        Assert.True((await StoredResponse(Guid.Parse(r["requestId"].GetString()!))).GetProperty("fallback").GetBoolean());
    }

    /// <summary>Hết lượt rồi thì không gọi AI nữa, kể cả khi các lần trước có lần dự phòng: lần dự phòng không làm mất lượt.</summary>
    [Fact]
    public async Task Fallback_calls_do_not_consume_quota_but_normal_calls_do()
    {
        var m = await MemberWithPlaces("aihttp-fallback-mix");
        var before = await Used(m);
        var fallback = true;
        _factory.Ai.Respond = (call, _) => Task.FromResult(FakeAiService.Json(new
        {
            fallback,
            places = new object[] { new { place_id = CandidateIds(call)[0], rank = 1, reason = "x" } },
        }));

        for (var i = 0; i < 3; i++)
        {
            (await Post("/api/ai/place-suggestions", m, new { area = Area })).Ok();
        }

        Assert.Equal(before, await Used(m));
        fallback = false;
        (await Post("/api/ai/place-suggestions", m, new { area = Area })).Ok();
        Assert.Equal(before + 1, await Used(m));
        Assert.Equal(4, await ApiClient.Count(
            "select count(*) from ai_requests where user_id = @u and response is not null", ("u", m.Id)));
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

    /// <summary>Tên trường điểm, số đánh giá, phân tích review của nguồn ngoài mà AI_service có thể gửi kèm (BR-PLC-19, BR-PLC-21).</summary>
    private static readonly string[] ExternalScoreKeys =
    [
        "rating", "review_count", "reviewCount", "rating_bayes", "ratingBayes", "rating_raw", "ratingRaw", "romantic_pct",
        "romanticPct", "absa_couple", "absaCouple", "topsis_score", "topsisScore", "source_rating",
    ];

    private static IEnumerable<string> PropertyNames(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().SelectMany(p => PropertyNames(p.Value).Prepend(p.Name)),
        JsonValueKind.Array => e.EnumerateArray().SelectMany(PropertyNames),
        _ => [],
    };

    private static void AssertNoExternalScores(JsonElement json, string where)
    {
        var leaked = PropertyNames(json).Intersect(ExternalScoreKeys).ToList();
        Assert.True(leaked.Count == 0, $"{where} lộ trường nguồn ngoài: {string.Join(", ", leaked)}");
    }

    private static async Task<JsonElement> StoredResponse(Guid requestId) =>
        JsonDocument.Parse((await ApiFixture.ScalarAsync<string>(
            "select response::text from ai_requests where id = @id", ("id", requestId)))!).RootElement.Clone();

    /// <summary>
    /// BR-PLC-19, BR-PLC-21: AI_service gửi kèm điểm, số đánh giá, phân tích review ngoài thì backend bỏ hết: không ra API, không
    /// lưu vào ai_requests. Lý do rỗng (null, "", khoảng trắng) thì dùng câu dự phòng chỉ từ thông tin quán; lý do có chữ giữ nguyên.
    /// </summary>
    [Fact]
    public async Task Suggestions_drop_external_scores_and_fill_empty_reasons_from_place_info()
    {
        var m = await MemberWithPlaces("aihttp-scores");
        _factory.Ai.Respond = (call, _) =>
        {
            var ids = CandidateIds(call);
            return Task.FromResult(FakeAiService.Json(new
            {
                ai_provider = "topsis_fallback",
                places = new object[]
                {
                    new { place_id = ids[0], rank = 1, reason = (string?)null, rating = 8.7, review_count = 120, rating_bayes = 8.1,
                          romantic_pct = 0.9, topsis_score = 0.8, name = "Tên khác", source_rating = 4.5 },
                    new { place_id = ids[1], rank = 2, reason = "  ", rating = 6.2, review_count = 3 },
                },
                rating = 9.0,
                tokens_used = (int?)null,
            }));
        };

        var r = (await Post("/api/ai/place-suggestions", m, new { area = Area, limit = 5 })).Ok();

        AssertNoExternalScores(r.Body, "Response API");
        AssertNoExternalScores(await StoredResponse(Guid.Parse(r["requestId"].GetString()!)), "ai_requests.response");
        var places = r["places"].EnumerateArray().ToList();
        Assert.Equal(2, places.Count);
        foreach (var p in places)
        {
            var name = p.GetProperty("place").GetProperty("name").GetString()!;
            var category = p.GetProperty("place").GetProperty("category").GetString()!.ToLowerInvariant();
            var reason = p.GetProperty("reason").GetString()!;
            Assert.StartsWith($"{name}: {category}", reason);
            Assert.Contains("cách tâm khu vực đã chọn khoảng", reason);
            Assert.DoesNotContain("đánh giá", reason);
        }
    }

    [Fact]
    public async Task Plan_drops_external_scores_and_fills_empty_stop_reason()
    {
        var m = await MemberWithPlaces("aihttp-plan-scores");
        var date = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd");
        _factory.Ai.Respond = (call, _) =>
        {
            var ids = CandidateIds(call);
            return Task.FromResult(FakeAiService.Json(new
            {
                title = "Tối thứ bảy",
                stops = new object[]
                {
                    new { order = 1, place_id = ids[0], start_time = "18:00", reason = "", rating = 8.0, review_count = 40 },
                    new { order = 2, place_id = ids[1], start_time = "19:45", reason = "Đi dạo sau bữa tối.", rating_bayes = 7.5 },
                },
            }));
        };

        var r = (await Post("/api/ai/plans", m, new { area = Area, planDate = date, stops = 2 })).Ok();

        AssertNoExternalScores(r.Body, "Response API");
        AssertNoExternalScores(await StoredResponse(Guid.Parse(r["requestId"].GetString()!)), "ai_requests.response");
        var items = r["items"].EnumerateArray().ToList();
        var first = items[0];
        Assert.StartsWith($"{first.GetProperty("place").GetProperty("name").GetString()}: ", first.GetProperty("note").GetString());
        Assert.Equal("Đi dạo sau bữa tối.", items[1].GetProperty("note").GetString());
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
