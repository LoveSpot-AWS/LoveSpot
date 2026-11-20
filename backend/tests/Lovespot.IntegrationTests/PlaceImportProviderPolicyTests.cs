using Lovespot.Business.Common;
using Lovespot.Business.Places;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;
using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Lovespot.IntegrationTests;

/// <summary>
/// BR-PLC-23: bộ nhập chỉ ghi quán có nguồn dữ liệu được phép ở môi trường (Places:AllowedDataProviders). Development, Staging:
/// osm, prod_r, pilot_p; Production: chỉ osm; thiếu cấu hình thì từ chối mọi dòng. Dòng bị từ chối báo lỗi riêng, dòng khác vẫn nạp.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlaceImportProviderPolicyTests(ApiFixture fixture)
{
    private static string Csv(string run) =>
        "external_id,name,address,lat,lng,category\n"
        + $"osm_{run},Quán OSM,1 Đường A,10.7,106.7,Cà phê\n"
        + $"prod_r_{run},Quán Foody,1 Đường A,10.7,106.7,Cà phê\n"
        + $"pilot_p_{run},Quán pilot,1 Đường A,10.7,106.7,Cà phê\n";

    private static Task<int> Count(string run) =>
        ApiClient.Count("select count(*) from places where external_id like '%' || @r", ("r", run));

    /// <summary>Service nạp với cấu hình nguồn của một môi trường khác (Production, thiếu cấu hình), cùng database test.</summary>
    private async Task<PlaceImportReport> Import(DataProviderPolicy policy, string csv, bool dryRun = false)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var service = new PlaceImportService(
            sp.GetRequiredService<IPlaceRepository>(), sp.GetRequiredService<IExclusiveLock>(), sp.GetRequiredService<IUnitOfWork>(),
            sp.GetRequiredService<IAuditActorScope>(), TimeProvider.System, policy);
        return await service.ImportAsync(csv, dryRun, CancellationToken.None);
    }

    [Fact]
    public async Task Development_config_allows_osm_prod_r_pilot_p_and_rejects_other_providers()
    {
        var run = ApiClient.Run("dev");
        using var scope = fixture.Services.CreateScope();
        var importer = scope.ServiceProvider.GetRequiredService<IPlaceImportService>();

        // Cấu hình của API trong test là appsettings.Development.json.
        var report = await importer.ImportAsync(Csv(run), dryRun: true, CancellationToken.None);
        Assert.Equal(3, report.PlacesCreated);
        Assert.Empty(report.Errors);

        var withColumn = "external_id,name,address,lat,lng,category,data_provider\n"
            + $"x_{run},Quán đối tác,1 Đường A,10.7,106.7,Cà phê,partner_x\n";
        var rejected = await importer.ImportAsync(withColumn, dryRun: false, CancellationToken.None);
        Assert.Equal(0, rejected.PlacesCreated);
        var message = Assert.Single(rejected.Errors.Single(e => e.Line == 2).Errors);
        Assert.Equal(
            "Nguồn dữ liệu \"partner_x\" không được phép nhập ở môi trường này (BR-PLC-23). Places:AllowedDataProviders: osm, pilot_p, prod_r.",
            message);
        Assert.Equal(0, await Count(run));
    }

    [Fact]
    public async Task Production_config_imports_only_osm_and_reports_each_rejected_row()
    {
        var run = ApiClient.Run("prod");
        var report = await Import(DataProviderPolicy.Of("osm"), Csv(run));

        Assert.Equal(1, report.PlacesCreated);
        Assert.Equal(3, report.TotalRows);
        Assert.Equal(1, report.ValidRows);
        Assert.Equal([3, 4], report.Errors.Select(e => e.Line));
        Assert.Equal([$"prod_r_{run}", $"pilot_p_{run}"], report.Errors.Select(e => e.ExternalId));
        Assert.All(report.Errors, e => Assert.Contains("không được phép nhập ở môi trường này (BR-PLC-23)", Assert.Single(e.Errors)));
        Assert.Equal(1, await Count(run));
        Assert.Equal("osm", await ApiFixture.ScalarAsync<string>("select data_provider from places where external_id = @e", ("e", $"osm_{run}")));
    }

    [Fact]
    public async Task Missing_config_rejects_every_row_including_dry_run()
    {
        var run = ApiClient.Run("none");
        foreach (var dryRun in new[] { true, false })
        {
            var report = await Import(DataProviderPolicy.NotConfigured, Csv(run), dryRun);
            Assert.Equal(0, report.PlacesCreated);
            Assert.Equal([2, 3, 4], report.Errors.Select(e => e.Line));
            Assert.All(report.Errors, e => Assert.EndsWith("chưa cấu hình, nên không nguồn nào được phép.", Assert.Single(e.Errors)));
        }

        Assert.Equal(0, await Count(run));
    }

    [Fact]
    public async Task Rejected_rows_keep_line_order_with_parse_errors()
    {
        var run = ApiClient.Run("order");
        var csv = "external_id,name,address,lat,lng,category\n"
            + $"prod_r_{run},Quán Foody,1 Đường A,10.7,106.7,Cà phê\n"
            + $"osm_{run},Quán thiếu địa chỉ,,10.7,106.7,Cà phê\n"
            + $"osm_b{run},Quán OSM,1 Đường A,10.7,106.7,Cà phê\n";
        var report = await Import(DataProviderPolicy.Of("osm"), csv, dryRun: true);
        Assert.Equal([2, 3], report.Errors.Select(e => e.Line));
        Assert.Contains("BR-PLC-23", report.Errors[0].Errors[0]);
        Assert.Contains("Thiếu address.", report.Errors[1].Errors);
        Assert.Equal(1, report.PlacesCreated);
    }
}
