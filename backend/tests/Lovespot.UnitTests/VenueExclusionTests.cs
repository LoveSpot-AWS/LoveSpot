extern alias tools;

using tools::Lovespot.Tools;

namespace Lovespot.UnitTests;

/// <summary>
/// Gói dữ liệu v4: loại quán theo data/exclude-venues.json khỏi venues_master.csv, file nhập PostgreSQL và reviews.csv (bỏ mọi
/// review của quán); dòng còn lại giữ nguyên từng byte.
/// </summary>
public class VenueExclusionTests
{
    private const string Bom = "﻿";

    private static readonly VenueExclusion.ExcludeList List = VenueExclusion.Load("""
        {
          "description": "test",
          "venues": [
            { "venue_id": "prod_r_bad", "uuid": "6a7915a4-27dd-5071-bcdb-2e8dffcda412", "name": "Foody HCM", "reason": "Dòng rác khi cào", "added": "2026-11-18" }
          ]
        }
        """);

    [Fact]
    public void Venues_master_drops_row_by_venue_id_and_keeps_other_bytes()
    {
        var csv = Bom + "venue_id,uuid,name,address\nosm_1,u1,Quán A,\"1 Lê Lợi, Q1\"\nprod_r_bad,6a7915a4-27dd-5071-bcdb-2e8dffcda412,Foody HCM,\"244 Cống Quỳnh\"\nosm_2,u2,Quán B,x\n";

        var (output, report) = VenueExclusion.Apply(csv, List);

        Assert.Equal(Bom + "venue_id,uuid,name,address\nosm_1,u1,Quán A,\"1 Lê Lợi, Q1\"\nosm_2,u2,Quán B,x\n", output);
        Assert.Equal((3, 2), (report.RowsBefore, report.RowsAfter));
        Assert.Equal(new[] { (3, "prod_r_bad") }, report.Removed);
    }

    [Fact]
    public void Import_file_drops_row_by_external_id()
    {
        var csv = "external_id,name,lat\nosm_1,Quán A,10.7\nPROD_R_BAD,Foody HCM,10.77\n";

        var (output, report) = VenueExclusion.Apply(csv, List);

        Assert.Equal("external_id,name,lat\nosm_1,Quán A,10.7\n", output);
        Assert.Single(report.Removed);
        Assert.Equal(new[] { "external_id" }, report.IdColumnsUsed);
    }

    [Fact]
    public void Reviews_drop_every_review_of_the_venue_including_multiline_text()
    {
        var csv = "review_id,venue_id,venue_uuid,review_text\r\n"
                  + "r1,prod_r_bad,6a7915a4-27dd-5071-bcdb-2e8dffcda412,\"Dòng 1\nDòng 2\"\r\n"
                  + "r2,osm_1,u1,Ngon\r\n"
                  + "r3,prod_r_bad,6a7915a4-27dd-5071-bcdb-2e8dffcda412,\"Có \"\"nháy\"\", phẩy\"\r\n"
                  + "r4,khac,6a7915a4-27dd-5071-bcdb-2e8dffcda412,Chỉ khớp uuid\r\n";

        var (output, report) = VenueExclusion.Apply(csv, List);

        Assert.Equal("review_id,venue_id,venue_uuid,review_text\r\nr2,osm_1,u1,Ngon\r\n", output);
        Assert.Equal(3, report.Removed.Count);
        Assert.Equal((4, 1), (report.RowsBefore, report.RowsAfter));
    }

    [Fact]
    public void Nothing_to_exclude_returns_identical_bytes()
    {
        var csv = Bom + "venue_id,name\nosm_1,\"Quán \"\"A\"\"\"\nosm_2,B";

        var (output, report) = VenueExclusion.Apply(csv, List);

        Assert.Equal(csv, output);
        Assert.Empty(report.Removed);
    }

    [Fact]
    public void Id_must_match_whole_cell_not_substring()
    {
        var csv = "venue_id,name\nprod_r_bad_2,Quán khác\nx_prod_r_bad,Quán khác nữa\n";

        Assert.Empty(VenueExclusion.Apply(csv, List).Report.Removed);
    }

    [Fact]
    public void File_without_id_column_is_rejected() =>
        Assert.Throws<FormatException>(() => VenueExclusion.Apply("name,address\nA,B\n", List));

    [Theory]
    [InlineData("""{ "venues": [ { "venue_id": "x" } ] }""")]
    [InlineData("""{ "venues": [ { "reason": "rác" } ] }""")]
    [InlineData("""{ "khac": [] }""")]
    [InlineData("không phải json")]
    public void Invalid_list_is_rejected(string json) =>
        Assert.Throws<FormatException>(() => VenueExclusion.Load(json));

    [Fact]
    public void Repo_list_excludes_foody_hcm_and_wrong_coordinate_venues_with_reason()
    {
        var path = Path.Combine(RepoRoot(), "data", "exclude-venues.json");
        var list = VenueExclusion.Load(File.ReadAllText(path));

        // v4: Foody HCM (dòng rác); v5: 5 quán Quận 2, Quận 9 có tọa độ dự phòng sát 244 Cống Quỳnh.
        Assert.Equal(
            ["prod_r_721119cc3541", "prod_r_11e530115ea7", "prod_r_36952e7df204", "prod_r_6bb59fe83ef1", "prod_r_a94e452424e0", "prod_r_b82885efa999"],
            list.Venues.Select(v => v.VenueId));
        Assert.Equal("6a7915a4-27dd-5071-bcdb-2e8dffcda412", list.Venues[0].Uuid);
        Assert.Contains("rác", list.Venues[0].Reason);
        Assert.All(list.Venues.Skip(1), v =>
        {
            Assert.False(string.IsNullOrEmpty(v.Uuid));
            Assert.StartsWith("Tọa độ sai, trùng tọa độ dự phòng khi cào", v.Reason);
        });
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "manifest.json")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Không tìm thấy gốc repo (data/manifest.json).");
    }
}
