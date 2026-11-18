using Lovespot.Business.AiPlans;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.UnitTests;

/// <summary>BR-PLC-21: lý do dự phòng khi AI_service trả lý do rỗng chỉ dựa trên thông tin quán.</summary>
public class AiReasonFallbackTests
{
    private static PlaceWithTags Place(int? min = null, int? max = null, IReadOnlyList<string>? tags = null,
        decimal lat = 10.775m, decimal lng = 106.700m) =>
        new(new Place { Name = "Quán Mây", Address = "1 Lê Lợi", Lat = lat, Lng = lng, PriceMin = min, PriceMax = max },
            "Nhà hàng", tags ?? []);

    private static readonly MapArea Area = new(10.76m, 10.79m, 106.69m, 106.71m);

    [Fact]
    public void Uses_category_price_food_tags_and_distance_only()
    {
        var reason = AiReasonFallback.For(Place(50000, 330000, ["Món Việt", "Lẩu", "Nướng", "Hải sản"]), Area);

        Assert.Equal("Quán Mây: nhà hàng; giá 50.000–330.000 đ; món: Món Việt, Lẩu, Nướng; cách tâm khu vực đã chọn khoảng 0,0 km.", reason);
    }

    [Theory]
    [InlineData(40000, null, "giá từ 40.000 đ")]
    [InlineData(null, 90000, "giá đến 90.000 đ")]
    [InlineData(60000, 60000, "giá 60.000 đ")]
    public void Price_variants(int? min, int? max, string expected) =>
        Assert.Contains(expected, AiReasonFallback.For(Place(min, max), null));

    [Fact]
    public void Missing_price_tags_and_area_leave_only_name_and_category() =>
        Assert.Equal("Quán Mây: nhà hàng.", AiReasonFallback.For(Place(), null));

    [Fact]
    public void Distance_from_area_center_in_km() =>
        // Tâm khung 10,775; 106,70. Quán lệch 0,009 độ vĩ ≈ 1,0 km.
        Assert.Contains("khoảng 1,0 km", AiReasonFallback.For(Place(lat: 10.784m), Area));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_ai_reason_uses_fallback(string? aiReason) =>
        Assert.Equal("Quán Mây: nhà hàng.", AiReasonFallback.Resolve(aiReason, Place(), null));

    [Fact]
    public void Ai_reason_with_text_is_kept_as_is() =>
        Assert.Equal(" Hợp buổi tối. ", AiReasonFallback.Resolve(" Hợp buổi tối. ", Place(), null));

    [Fact]
    public void Fallback_never_mentions_reviews_or_external_scores()
    {
        var reason = AiReasonFallback.For(Place(50000, 100000, ["Món Việt"]), Area).ToLowerInvariant();

        foreach (var word in new[] { "đánh giá", "review", "sao", "điểm", "thực khách", "lãng mạn", "view" })
        {
            Assert.DoesNotContain(word, reason);
        }
    }
}
