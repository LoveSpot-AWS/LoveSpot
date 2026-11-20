using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// BR-AI-02 (20/11/2026): không giới hạn lượt AI trong ngày, chỉ giới hạn tốc độ ai.rate_limit_per_minute (mặc định 5) yêu cầu gợi ý
/// và tạo plan mỗi phút; Member theo tài khoản, Guest theo IP (BR-AI-19). Vượt thì 429 AI_RATE_LIMITED. "Cách nhau hơn 1 phút" giả lập
/// bằng cách lùi created_at của các lần gọi đã lưu, không chờ thật.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AiRateLimitTests(ApiFixture fixture)
{
    private static int _ip;

    private static readonly object Area = new { minLat = 10.69, maxLat = 10.71, minLng = 106.69, maxLng = 106.71 };

    private readonly ApiClient _api = new(fixture);

    private ApiClient Guest() => new(fixture) { ClientIp = $"192.0.2.{Interlocked.Increment(ref _ip) % 250 + 1}" };

    private static Task<int> Limit() => ApiFixture.ScalarAsync<int>(
        "select (value #>> '{}')::int from system_settings where key = 'ai.rate_limit_per_minute'");

    private static Task<int> Logged(Who who) =>
        ApiClient.Count("select count(*) from ai_requests where user_id = @u", ("u", who.Id));

    /// <summary>Lùi mọi lần gọi đã lưu của người dùng 2 phút, như thể lần gọi tiếp theo cách lần trước hơn 1 phút.</summary>
    private static Task AgeMemberCalls(Who who) => ApiFixture.ExecuteAsync(
        "update ai_requests set created_at = created_at - interval '2 minutes' where user_id = @u", ("u", who.Id));

    private async Task<Who> MemberWithPlaces(string name)
    {
        var m = await _api.Member(name);
        await _api.Place(m, $"Quán {name} 1");
        await _api.Place(m, $"Quán {name} 2");
        return m;
    }

    private Task<Res> Suggest(Who who) => _api.Post("/api/ai/place-suggestions", who.Token, new { area = Area });

    private Task<Res> Plan(Who who) => _api.Post("/api/ai/plans", who.Token,
        new { area = Area, planDate = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd"), stops = 2 });

    [Fact]
    public async Task Seed_rate_limit_is_5_per_minute_and_guest_daily_quota_is_gone()
    {
        Assert.Equal(5, await Limit());
        Assert.Equal(0, await ApiClient.Count("select count(*) from system_settings where key = 'ai.guest_daily_quota'"));
    }

    /// <summary>Không giới hạn lượt trong ngày: 20 lần gọi, mỗi lần cách nhau hơn 1 phút, đều 200 (gói Free không còn 3 lượt/ngày).</summary>
    [Fact]
    public async Task BR_AI_02_twenty_calls_a_minute_apart_all_succeed()
    {
        var m = await MemberWithPlaces("rate-day");

        for (var i = 0; i < 20; i++)
        {
            (await (i % 2 == 0 ? Suggest(m) : Plan(m))).Ok();
            await AgeMemberCalls(m);
        }

        Assert.Equal(20, await Logged(m));
    }

    /// <summary>
    /// Trong 1 phút: N lần đầu (gợi ý và plan tính chung) qua, lần N+1 bị 429 AI_RATE_LIMITED kèm limitPerMinute, không gọi AI và không
    /// lưu lần bị chặn. Sau 1 phút gọi lại được.
    /// </summary>
    [Fact]
    public async Task BR_AI_02_member_over_limit_in_a_minute_gets_429_then_recovers()
    {
        var m = await MemberWithPlaces("rate-burst");
        var limit = await Limit();

        for (var i = 0; i < limit; i++)
        {
            (await (i % 2 == 0 ? Suggest(m) : Plan(m))).Ok();
        }

        var blocked = (await Suggest(m)).Fails(429, "AI_RATE_LIMITED");
        Assert.Equal(limit, blocked["limitPerMinute"].GetInt32());
        Assert.Equal("Bạn thao tác quá nhanh, thử lại sau ít phút.", blocked["title"].GetString());
        (await Plan(m)).Fails(429, "AI_RATE_LIMITED");
        Assert.Equal(limit, await Logged(m));

        await AgeMemberCalls(m);
        (await Suggest(m)).Ok();
    }

    /// <summary>Lần AI lỗi (503) và lần dự phòng vẫn được lưu nên vẫn tính vào giới hạn tốc độ (chống spam, BR-AI-05).</summary>
    [Fact]
    public async Task BR_AI_02_failed_and_fallback_calls_count_toward_rate_limit()
    {
        var m = await MemberWithPlaces("rate-fail");
        var limit = await Limit();

        for (var i = 0; i < limit; i++)
        {
            var note = i % 2 == 0 ? "[ai-fail]" : "[ai-fallback]";
            var r = await _api.Post("/api/ai/place-suggestions", m.Token, new { area = Area, note });
            Assert.Equal(i % 2 == 0 ? 503 : 200, r.Status);
        }

        (await Suggest(m)).Fails(429, "AI_RATE_LIMITED");
    }

    /// <summary>BR-AI-19: Guest tính theo IP; IP khác và Member không bị ảnh hưởng.</summary>
    [Fact]
    public async Task BR_AI_19_guest_rate_limit_is_per_ip()
    {
        var m = await MemberWithPlaces("rate-guest");
        var limit = await Limit();
        var guest = Guest();

        for (var i = 0; i < limit; i++)
        {
            (await guest.Post("/api/ai/place-suggestions", body: new { area = Area })).Ok();
        }

        (await guest.Post("/api/ai/place-suggestions", body: new { area = Area })).Fails(429, "AI_RATE_LIMITED");
        (await Guest().Post("/api/ai/place-suggestions", body: new { area = Area })).Ok();
        (await Suggest(m)).Ok();
    }

    [Fact]
    public async Task Quota_endpoint_is_removed()
    {
        var m = await _api.Member("rate-quota");
        Assert.Equal(404, (await _api.Get("/api/ai/quota", m.Token)).Status);
    }
}
