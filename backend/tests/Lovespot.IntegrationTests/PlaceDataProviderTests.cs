using Lovespot.Business.Places;
using Lovespot.DataAccess.Migrations;
using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Lovespot.IntegrationTests;

/// <summary>
/// places.data_provider (ERD bản 14): nhà cung cấp dữ liệu của quán nhập vào, để ghi nguồn OSM (BR-PLC-22). Migration điền một lần
/// theo tiền tố đầy đủ của external_id; bộ nhập (BR-PLC-17) điền khi tạo quán; API chi tiết địa điểm trả về.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlaceDataProviderTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<string?> Provider(string externalId) =>
        ApiFixture.ScalarAsync<string>("select data_provider from places where external_id = @e", ("e", externalId));

    /// <summary>Thêm quán thẳng vào bảng như trước khi có cột (data_provider trống).</summary>
    private static Task InsertPlace(string externalId, string source) =>
        ApiFixture.ExecuteAsync(
            """
            insert into places (id, external_id, name, address, lat, lng, category_id, source, status, created_at)
            values (gen_random_uuid(), @e, 'Quán backfill', '1 Đường A', 10.7, 106.7, (select min(id) from categories), @s, 'active', now())
            """,
            ("e", externalId), ("s", source));

    /// <summary>
    /// Migration PlaceDataProvider: khớp cả tiền tố osm_, prod_r_, pilot_p_ (không tách theo dấu "_" đầu tiên); tiền tố lạ, quán
    /// user, shop giữ trống; chạy lại không đổi gì.
    /// </summary>
    [Fact]
    public async Task Migration_backfill_matches_full_prefix_and_only_imported_places()
    {
        var run = ApiClient.Run("dp");
        var cases = new (string Id, string Source, string? Expected)[]
        {
            ($"osm_{run}", "imported", "osm"),
            ($"prod_r_{run}", "imported", "prod_r"),
            ($"pilot_p_{run}", "imported", "pilot_p"),
            ($"prod_{run}", "imported", null),
            ($"pilot_{run}", "imported", null),
            ($"osmx_{run}", "imported", null),
            ($"OSM_{run}", "imported", null),
            ($"osm_u{run}", "user", null),
            ($"osm_s{run}", "shop", null),
        };
        foreach (var (id, source, _) in cases)
        {
            await InsertPlace(id, source);
        }

        await ApiFixture.ExecuteAsync(PlaceDataProvider.BackfillSql);
        await ApiFixture.ExecuteAsync(PlaceDataProvider.BackfillSql);

        foreach (var (id, _, expected) in cases)
        {
            Assert.True(expected == await Provider(id), $"{id}: mong đợi {expected ?? "null"}, nhận {await Provider(id) ?? "null"}");
        }
    }

    /// <summary>Bộ nhập điền data_provider: từ cột data_provider, không có thì từ tiền tố; tiền tố lạ thì bỏ dòng.</summary>
    [Fact]
    public async Task Importer_fills_data_provider_and_detail_api_returns_it()
    {
        var run = ApiClient.Run("imp");
        var csv = "external_id,name,address,lat,lng,category,data_provider\n"
            + $"osm_{run},Quán OSM,1 Đường A,10.7,106.7,Cà phê,\n"
            + $"prod_r_{run},Quán prod,1 Đường A,10.7,106.7,Cà phê,\n"
            + $"ext_{run},Quán có nguồn,1 Đường A,10.7,106.7,Cà phê,partner_x\n"
            + $"lạ_{run},Quán lạ,1 Đường A,10.7,106.7,Cà phê,\n";

        PlaceImportReport report;
        using (var scope = fixture.Services.CreateScope())
        {
            report = await scope.ServiceProvider.GetRequiredService<IPlaceImportService>().ImportAsync(csv, dryRun: false, CancellationToken.None);
        }

        Assert.Equal(3, report.PlacesCreated);
        Assert.Contains(report.Errors.Single(e => e.Line == 5).Errors, m => m.StartsWith("Không xác định được nguồn dữ liệu"));
        Assert.Equal("osm", await Provider($"osm_{run}"));
        Assert.Equal("prod_r", await Provider($"prod_r_{run}"));
        Assert.Equal("partner_x", await Provider($"ext_{run}"));
        Assert.Equal(0, await ApiClient.Count("select count(*) from places where external_id = @e", ("e", $"lạ_{run}")));

        var osmId = await ApiFixture.ScalarAsync<Guid>("select id from places where external_id = @e", ("e", $"osm_{run}"));
        Assert.Equal("osm", (await _api.Get($"/api/places/{osmId}")).Ok().Body.GetProperty("dataProvider").GetString());

        var member = await _api.Member("dp-user");
        var userPlace = await _api.Place(member, "Quán người dùng dp");
        Assert.Null(await ApiFixture.ScalarAsync<string>("select data_provider from places where id = @id", ("id", userPlace)));
        Assert.Equal(System.Text.Json.JsonValueKind.Null,
            (await _api.Get($"/api/places/{userPlace}")).Ok().Body.GetProperty("dataProvider").ValueKind);
    }
}
