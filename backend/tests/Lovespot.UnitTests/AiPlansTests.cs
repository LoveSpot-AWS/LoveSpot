using Lovespot.Business.AiPlans;
using Lovespot.Business.Common;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Repositories;
using Microsoft.Extensions.Configuration;

namespace Lovespot.UnitTests;

public class VietnamDayTests
{
    [Fact]
    public void BR_AI_02_day_starts_at_midnight_vietnam_time() =>
        Assert.Equal(new DateTime(2026, 11, 8, 17, 0, 0, DateTimeKind.Utc), VietnamTime.StartOfDayUtc(new DateOnly(2026, 11, 9)));
}

public class AiRequestValidationTests
{
    [Theory]
    [InlineData(2, true)]
    [InlineData(5, true)]
    [InlineData(1, false)]
    [InlineData(6, false)]
    public void Ai_plan_has_2_to_5_stops(int stops, bool valid) =>
        Assert.Equal(valid, new PlanGenerationRequestValidator()
            .Validate(new PlanGenerationRequest(new DateOnly(2030, 1, 1), null, null, null, stops, null, false, null)).IsValid);

    [Fact]
    public void Map_area_must_be_ordered() =>
        Assert.False(new PlaceSuggestionRequestValidator()
            .Validate(new PlaceSuggestionRequest(new MapArea(11, 10, 106, 107), null, null, null, false, null)).IsValid);

    [Fact]
    public void Plan_has_1_to_10_items()
    {
        var validator = new CreatePlanRequestValidator();
        PlanItemRequest Item() => new(Guid.NewGuid(), null, null);

        Assert.True(validator.Validate(new CreatePlanRequest("Tối thứ bảy", null, false, null, [Item()])).IsValid);
        Assert.False(validator.Validate(new CreatePlanRequest("Tối thứ bảy", null, false, null, [])).IsValid);
        Assert.False(validator.Validate(new CreatePlanRequest("Tối thứ bảy", null, false, null,
            Enumerable.Range(0, 11).Select(_ => Item()).ToList())).IsValid);
        Assert.False(validator.Validate(new CreatePlanRequest("  ", null, false, null, [Item()])).IsValid);
    }
}

public class FakeAiClientTests
{
    private static readonly FakeAiClient Client = new(new ConfigurationBuilder().Build());

    private static AiCandidatePlace Place(string name, string category, int? priceMin, params string[] tags) =>
        new(Guid.NewGuid(), name, category, priceMin, null, 10.7m, 106.7m, tags);

    [Fact]
    public async Task Ranks_places_matching_interests_of_both_partners_first()
    {
        var restaurant = Place("Nhà hàng", "Nhà hàng", 200000);
        var cafe = Place("Cà phê", "Cà phê", 30000);
        var cinema = Place("Rạp", "Giải trí", 90000, "Xem phim");

        var result = await Client.SuggestPlacesAsync(
            new AiPlaceSuggestionRequest(["Cà phê"], ["Xem phim"], null, null, 2, [restaurant, cafe, cinema]), CancellationToken.None);

        Assert.Equal(2, result.Places.Count);
        Assert.DoesNotContain(result.Places, p => p.PlaceId == restaurant.Id);
        Assert.Equal([1, 2], result.Places.Select(p => p.Rank));
    }

    [Fact]
    public async Task Plan_stops_are_90_minutes_apart()
    {
        var result = await Client.GeneratePlanAsync(
            new AiPlanRequest(new DateOnly(2030, 1, 1), new TimeOnly(18, 0), 2, [], [], null, null,
                [Place("A", "Cà phê", 1), Place("B", "Cà phê", 1), Place("C", "Cà phê", 1)]),
            CancellationToken.None);

        Assert.Equal([new TimeOnly(18, 0), new TimeOnly(19, 30)], result.Stops.Select(s => s.StartTime));
    }

    [Fact]
    public async Task BR_AI_15_simulates_fallback_on_keyword()
    {
        var normal = await Client.SuggestPlacesAsync(
            new AiPlaceSuggestionRequest([], [], null, "bình thường", 1, [Place("A", "Cà phê", 1)]), CancellationToken.None);
        var fallback = await Client.SuggestPlacesAsync(
            new AiPlaceSuggestionRequest([], [], null, "thử [ai-fallback]", 1, [Place("A", "Cà phê", 1)]), CancellationToken.None);

        Assert.False(normal.Fallback);
        Assert.Null(normal.FallbackReason);
        Assert.True(fallback.Fallback);
        Assert.Equal("llm_rate_limited", fallback.FallbackReason);
        Assert.Single(fallback.Places);

        var noLlm = await Client.SuggestPlacesAsync(
            new AiPlaceSuggestionRequest([], [], null, "thử [ai-no-llm]", 1, [Place("A", "Cà phê", 1)]), CancellationToken.None);
        Assert.True(noLlm.Fallback);
        Assert.Equal("llm_unavailable", noLlm.FallbackReason);
    }

    [Fact]
    public async Task BR_AI_15_simulates_failure_on_keyword() =>
        await Assert.ThrowsAsync<AiServiceException>(() => Client.SuggestPlacesAsync(
            new AiPlaceSuggestionRequest([], [], null, "thử [ai-fail]", 1, [Place("A", "Cà phê", 1)]), CancellationToken.None));
}

public class CandidateRankingTests
{
    private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime New = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    private static CandidateScore Candidate(string name, int matches, decimal distance, DateTime freshness) => new()
    {
        Place = new Lovespot.DataAccess.Entities.Place { Name = name, Address = name },
        Matches = matches,
        Distance = distance,
        Freshness = freshness,
    };

    private static IReadOnlyList<string> Rank(params CandidateScore[] candidates) =>
        CandidateRanking.Order(candidates.AsQueryable()).Select(c => c.Place.Name).ToList();

    [Fact]
    public void More_matching_tags_first_even_if_farther_and_older() =>
        Assert.Equal(["khớp 2", "khớp 1", "khớp 0"], Rank(
            Candidate("khớp 0", 0, 0.0001m, New),
            Candidate("khớp 1", 1, 0.5m, Old),
            Candidate("khớp 2", 2, 0.9m, Old)));

    [Fact]
    public void Same_matches_closer_to_center_first() =>
        Assert.Equal(["gần", "vừa", "xa"], Rank(
            Candidate("xa", 1, 0.09m, New),
            Candidate("gần", 1, 0.0001m, Old),
            Candidate("vừa", 1, 0.01m, New)));

    [Fact]
    public void Same_matches_and_distance_newer_first() =>
        Assert.Equal(["mới", "cũ"], Rank(
            Candidate("cũ", 1, 0.01m, Old),
            Candidate("mới", 1, 0.01m, New)));
}
