using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>AI cho Guest theo IP (BR-AI-19), chỉ tính lượt có kết quả (BR-AI-15). Chuyển từ script e2e AiPlans.</summary>
[Collection(ApiCollection.Name)]
public sealed class AiGuestTests(ApiFixture fixture)
{
    private static int _ip;

    private static readonly object Area = new { minLat = 10.69, maxLat = 10.71, minLng = 106.69, maxLng = 106.71 };

    private ApiClient Guest() => new(fixture) { ClientIp = $"203.0.113.{Interlocked.Increment(ref _ip)}" };

    private static Task<int> GuestQuota() => ApiFixture.ScalarAsync<int>(
        "select (value #>> '{}')::int from system_settings where key = 'ai.guest_daily_quota'");

    private async Task EnsurePlace() => await new ApiClient(fixture).Place(await new ApiClient(fixture).Member("ai-g-place"), "Quán ai-guest");

    /// <summary>Gọi đồng thời nhiều hơn giới hạn: đúng số lượt giới hạn có kết quả, phần còn lại 429; IP khác không bị ảnh hưởng.</summary>
    [Fact]
    public async Task BR_AI_19_concurrent_guest_calls_from_one_ip_stop_at_daily_quota()
    {
        await EnsurePlace();
        var quota = await GuestQuota();
        var guest = Guest();

        var results = await Task.WhenAll(Enumerable.Range(0, quota + 3).Select(_ =>
            guest.Post("/api/ai/place-suggestions", body: new { area = Area })));

        Assert.Equal(quota, results.Count(r => r.Status == 200));
        Assert.All(results.Where(r => r.Status != 200), r => r.Fails(429, "AI_GUEST_QUOTA_EXCEEDED"));
        Assert.Equal(0, (await guest.Get("/api/ai/quota")).Ok()["remaining"].GetInt32());
        (await Guest().Post("/api/ai/place-suggestions", body: new { area = Area })).Ok();
    }

    [Fact]
    public async Task BR_AI_15_guest_failed_ai_call_is_logged_but_not_counted()
    {
        await EnsurePlace();
        var guest = Guest();
        var before = await ApiClient.Count("select count(*) from ai_requests where user_id is null");

        (await guest.Post("/api/ai/place-suggestions", body: new { area = Area, note = "[ai-fail]" })).Fails(503, "AI_UNAVAILABLE");

        Assert.Equal(before + 1, await ApiClient.Count("select count(*) from ai_requests where user_id is null"));
        Assert.Equal(await GuestQuota(), (await guest.Get("/api/ai/quota")).Ok()["remaining"].GetInt32());
    }

    /// <summary>BR-AI-15: Guest nhận gợi ý dự phòng (mô hình quá tải) thì vẫn có kết quả, lần gọi được lưu, không tính lượt.</summary>
    [Fact]
    public async Task BR_AI_15_guest_fallback_returns_result_but_is_not_counted()
    {
        await EnsurePlace();
        var guest = Guest();
        var before = await ApiClient.Count("select count(*) from ai_requests where user_id is null and response is not null");

        var r = (await guest.Post("/api/ai/place-suggestions", body: new { area = Area, note = "[ai-fallback]" })).Ok();

        Assert.True(r["fallback"].GetBoolean());
        Assert.NotEmpty(r["places"].EnumerateArray());
        Assert.Equal(before + 1, await ApiClient.Count("select count(*) from ai_requests where user_id is null and response is not null"));
        Assert.Equal(await GuestQuota(), (await guest.Get("/api/ai/quota")).Ok()["remaining"].GetInt32());
    }
}
