using Lovespot.Business.Places;

namespace Lovespot.UnitTests;

/// <summary>Id UUID v5 của địa điểm nạp (khớp AI_service) và ánh xạ file seed của AI_service (quyết định 17/11/2026).</summary>
public class ScrapedPlaceImportTests
{
    /// <summary>Giá trị lấy từ cột uuid của AI_service/data/venues_master.csv (Python: uuid5(uuid5(NAMESPACE_DNS, "lovespot.app"), venue_id)).</summary>
    [Theory]
    [InlineData("prod_r_005870abd55c", "b0ad9510-6d6a-5e2a-9eaa-1d22d0af11f1")]
    [InlineData("osm_10771425770", "0fa518a3-3a60-5657-9a0f-55d4836bcb69")]
    [InlineData("pilot_p_41eb5f3d1e1a", "2060acef-c99f-5473-94d0-40ce4362c854")]
    public void Place_id_is_uuid_v5_matching_ai_service(string externalId, string expected) =>
        Assert.Equal(Guid.Parse(expected), PlaceIds.FromExternalId(externalId));

    [Fact]
    public void Place_id_is_stable_and_version_5()
    {
        var a = PlaceIds.FromExternalId("osm_123");
        Assert.Equal(a, PlaceIds.FromExternalId("osm_123"));
        Assert.NotEqual(a, PlaceIds.FromExternalId("osm_124"));
        Assert.Equal(5, a.Version);
        // Namespace là uuid5(NAMESPACE_DNS, "lovespot.app"), không đổi.
        Assert.Equal(PlaceIds.UuidV5(PlaceIds.DnsNamespace, "lovespot.app"), PlaceIds.Namespace);
    }

    /// <summary>UUID v5 chuẩn RFC 4122: uuid5(NAMESPACE_DNS, "python.org") = 886313e1-3b8a-5372-9b90-0c9aee199e5d.</summary>
    [Fact]
    public void Uuid_v5_matches_rfc_reference_vector() =>
        Assert.Equal(Guid.Parse("886313e1-3b8a-5372-9b90-0c9aee199e5d"), PlaceIds.UuidV5(PlaceIds.DnsNamespace, "python.org"));

    private static PlaceImportRow Row(string category, params string[] tags) =>
        new(2, "prod_r_x", "Quán", "1 Lê Lợi", 10.7m, 106.7m, category, tags, null, null, null, null, [], "prod_r");

    [Theory]
    [InlineData("restaurant", "Nhà hàng")]
    [InlineData("fast_food", "Nhà hàng")]
    [InlineData("food_court", "Nhà hàng")]
    [InlineData("cafe", "Cà phê")]
    [InlineData("bakery", "Bánh & tráng miệng")]
    [InlineData("ice_cream", "Bánh & tráng miệng")]
    public void Categories_mapped(string source, string expected) =>
        Assert.Equal(expected, ScrapedPlaceMapping.Apply(Row(source)).Row!.Category);

    [Fact]
    public void Unknown_source_category_is_an_error_not_a_new_category()
    {
        var result = ScrapedPlaceMapping.Apply(Row("karaoke"));
        Assert.Null(result.Row);
        Assert.Contains("karaoke", result.Error);
    }

    /// <summary>BR-PLC-21, BR-PLC-19: chỉ giữ tag món ăn tiếng Việt; slug tiếng Anh và tag hẹn hò suy từ review bị bỏ.</summary>
    [Fact]
    public void Only_vietnamese_food_tags_kept()
    {
        var result = ScrapedPlaceMapping.Apply(Row("restaurant",
            "restaurant", "món việt", "vietnamese", "lãng mạn", "view đẹp", "riêng tư", "yên tĩnh", "hẹn hò",
            "trà_sữa", "trà_sữa_chân_châu", "Món Hàn", "đặc biệt", "sữa", "nhà_hàng"));

        Assert.Equal(["Món Việt", "Trà sữa", "Món Hàn"], result.Row!.Tags);
        Assert.Equal(
            ["restaurant", "vietnamese", "lãng mạn", "view đẹp", "riêng tư", "yên tĩnh", "hẹn hò", "đặc biệt", "sữa", "nhà_hàng"],
            result.DroppedTags);
    }

    [Fact]
    public void Date_tags_never_in_allow_list()
    {
        foreach (var tag in new[] { "lãng mạn", "view đẹp", "riêng tư", "yên tĩnh", "hẹn hò" })
        {
            Assert.False(ScrapedPlaceMapping.Tags.ContainsKey(tag), tag);
            Assert.DoesNotContain(tag, ScrapedPlaceMapping.Tags.Values, StringComparer.OrdinalIgnoreCase);
        }
    }
}
