using Lovespot.Business.Places;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// Nạp file seed của AI_service qua PlaceImportService với ánh xạ ScrapedPlaceMapping (BR-PLC-17, BR-PLC-18, BR-PLC-21; quyết định
/// 17/11/2026). Dữ liệu là vài dòng viết tay theo đúng dạng file seed, không dùng dữ liệu cào.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ScrapedPlaceImportTests(ApiFixture fixture)
{
    private static string Csv(string run) => $"""
        external_id,name,address,lat,lng,category,tags,price_min,price_max,open_hours,phone,images
        prod_r_{run}a,Quán Thử {run} A,"1 Lê Lợi, Quận 1, TP. HCM",10.775000,106.700100,restaurant,restaurant|món việt|vietnamese|lãng mạn|view đẹp|hẹn hò,100000,300000,"{"{"}""daily"": ""10:00-22:00""{"}"}",,
        osm_{run}b,Tiệm Bánh Thử {run} B,"2 Lê Lợi, Quận 1, TP. HCM",10.776000,106.701000,bakery,bakery|bánh_kem|yên tĩnh,,,,,
        osm_{run}c,Karaoke Thử {run} C,"3 Lê Lợi, Quận 1, TP. HCM",10.777000,106.702000,karaoke,,,,,,
        osm_{run}d,Thiếu Tọa Độ {run} D,"4 Lê Lợi, Quận 1, TP. HCM",,,cafe,,,,,,
        """;

    private Task<PlaceImportReport> Import(string csv, bool dryRun) =>
        fixture.WithServiceAsync<IPlaceImportService, PlaceImportReport>(s => s.ImportAsync(csv, dryRun, CancellationToken.None, scrapedMapping: true));

    [Fact]
    public async Task BR_PLC_17_scraped_import_maps_categories_tags_uses_uuid_v5_and_is_idempotent()
    {
        var run = Guid.NewGuid().ToString("N")[..10];
        var csv = Csv(run);
        var a = PlaceIds.FromExternalId($"prod_r_{run}a");
        var b = PlaceIds.FromExternalId($"osm_{run}b");

        // Chạy thử: thống kê như thật, không ghi gì.
        var dry = await Import(csv, dryRun: true);
        Assert.Equal((2, 0, 2), (dry.PlacesCreated, dry.SkippedExisting, dry.Errors.Count));
        Assert.Equal(0, await ApiClient.Count("select count(*) from places where external_id like @p", ("p", $"%{run}%")));

        var first = await Import(csv, dryRun: false);
        Assert.Equal((4, 2, 2, 0), (first.TotalRows, first.ValidRows, first.PlacesCreated, first.SkippedExisting));
        // Danh mục "Bánh & tráng miệng" có sẵn từ migration, Nhà hàng có sẵn từ dữ liệu nền: không tạo danh mục mới.
        Assert.Empty(first.CategoriesCreated);
        Assert.Contains(first.Errors, e => e.ExternalId == $"osm_{run}c" && e.Errors.Single().Contains("karaoke"));
        Assert.Contains(first.Errors, e => e.ExternalId == $"osm_{run}d");
        Assert.Equal(3, first.DroppedTags!["lãng mạn"] + first.DroppedTags["view đẹp"] + first.DroppedTags["hẹn hò"]);

        // Id là UUID v5 của external_id; danh mục, tag đã ánh xạ.
        Assert.Equal("Nhà hàng", await ApiFixture.ScalarAsync<string>(
            "select c.name from places p join categories c on c.id = p.category_id where p.id = @id", ("id", a)));
        Assert.Equal("Bánh & tráng miệng", await ApiFixture.ScalarAsync<string>(
            "select c.name from places p join categories c on c.id = p.category_id where p.id = @id", ("id", b)));
        Assert.Equal("Món Việt", await ApiFixture.ScalarAsync<string>(
            "select string_agg(t.name, '|' order by t.name) from place_tags pt join tags t on t.id = pt.tag_id where pt.place_id = @id", ("id", a)));
        Assert.Equal("Bánh kem", await ApiFixture.ScalarAsync<string>(
            "select string_agg(t.name, '|' order by t.name) from place_tags pt join tags t on t.id = pt.tag_id where pt.place_id = @id", ("id", b)));
        Assert.Equal(0, await ApiClient.Count(
            "select count(*) from place_tags pt join tags t on t.id = pt.tag_id where pt.place_id in (@a, @b) "
            + "and lower(t.name) in ('lãng mạn','view đẹp','riêng tư','yên tĩnh','hẹn hò','restaurant','vietnamese','bakery')",
            ("a", a), ("b", b)));
        Assert.Equal(2, await ApiClient.Count(
            "select count(*) from places where id in (@a, @b) and source = 'imported' and status = 'active'", ("a", a), ("b", b)));

        // BR-PLC-17: nhật ký ghi người thực hiện là script nạp dữ liệu.
        Assert.Equal("import", await ApiFixture.ScalarAsync<string>(
            "select actor_type from audit_logs where table_name = 'places' and record_id = @r order by id limit 1", ("r", a.ToString())));

        // Chạy lại: không tạo trùng, không đổi gì.
        var second = await Import(csv, dryRun: false);
        Assert.Equal((0, 2, 2), (second.PlacesCreated, second.SkippedExisting, second.Errors.Count));
        Assert.Empty(second.TagsCreated);
        Assert.Equal(2, await ApiClient.Count("select count(*) from places where external_id like @p", ("p", $"%{run}%")));
    }

    /// <summary>Địa điểm nạp hiện ra ở API công khai như mọi địa điểm active, với đúng id UUID v5.</summary>
    [Fact]
    public async Task Imported_place_is_served_with_its_uuid_v5_id()
    {
        var run = Guid.NewGuid().ToString("N")[..10];
        await Import(Csv(run), dryRun: false);
        var id = PlaceIds.FromExternalId($"prod_r_{run}a");

        var place = (await new ApiClient(fixture).Get($"/api/places/{id}")).Ok();
        Assert.Equal($"Quán Thử {run} A", place["name"].GetString());
        Assert.Equal("Nhà hàng", place["categoryName"].GetString());
    }
}
