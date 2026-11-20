using Lovespot.Business.Places;

namespace Lovespot.UnitTests;

/// <summary>Đọc file mẫu nhỏ Data/places-sample.csv theo docs/places-import-format.md (BR-PLC-17, BR-PLC-18).</summary>
public class PlaceImportParserTests
{
    private static string Sample() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "places-sample.csv"));

    [Fact]
    public void BR_PLC_18_sample_file_valid_and_invalid_rows()
    {
        var (rows, errors) = PlaceImportParser.Parse(Sample());

        Assert.Equal(["sample_0001", "sample_0002"], rows.Select(r => r.ExternalId));
        Assert.Equal([4, 5, 6, 7, 8, 9], errors.Select(e => e.Line));
    }

    [Fact]
    public void Quoted_values_tags_images_and_json_are_read()
    {
        var (rows, _) = PlaceImportParser.Parse(Sample());
        var may = rows[0];
        Assert.Equal("12 Lê Lợi, Quận 1, TP.HCM", may.Address);
        Assert.Equal(10.775000m, may.Lat);
        Assert.Equal(["Yên tĩnh", "Lãng mạn"], may.Tags);
        Assert.Equal(2, may.Images.Count);
        Assert.Equal("""{"mon":"07:00-22:00"}""", may.OpenHours);
        Assert.Equal("Nhà hàng \"Hoa Sen\"", rows[1].Name);
        Assert.Null(rows[1].PriceMin);
        Assert.Null(rows[1].Phone);
    }

    [Fact]
    public void BR_PLC_18_missing_address_coordinates_or_category_rejected_without_fake_values()
    {
        var (_, errors) = PlaceImportParser.Parse(Sample());
        Assert.Contains("Thiếu address.", errors.Single(e => e.Line == 4).Errors);
        Assert.Contains(errors.Single(e => e.Line == 5).Errors, m => m.StartsWith("lat"));
        Assert.Contains("Thiếu category.", errors.Single(e => e.Line == 9).Errors);
    }

    [Fact]
    public void BR_PLC_01_duplicate_external_id_in_file_rejected() =>
        Assert.Contains(PlaceImportParser.Parse(Sample()).Errors.Single(e => e.Line == 7).Errors, m => m.Contains("trùng với dòng 2"));

    [Fact]
    public void Price_order_json_and_image_url_checked()
    {
        var (_, errors) = PlaceImportParser.Parse(Sample());
        Assert.Contains(errors.Single(e => e.Line == 6).Errors, m => m.Contains("price_max"));
        Assert.Contains(errors.Single(e => e.Line == 8).Errors, m => m.Contains("JSON object"));
        Assert.Contains(errors.Single(e => e.Line == 9).Errors, m => m.Contains("URL"));
    }

    private const string Header = "external_id,name,address,lat,lng,category";

    private static (IReadOnlyList<PlaceImportRow> Rows, IReadOnlyList<PlaceImportError> Errors) ParseIds(params string[] ids) =>
        PlaceImportParser.Parse(Header + "\n" + string.Join("\n", ids.Select(id => $"{id},Quán,1 Đường A,10.7,106.7,Cà phê")) + "\n");

    /// <summary>ERD bản 14: không có cột data_provider thì suy từ tiền tố đầy đủ của external_id.</summary>
    [Fact]
    public void Data_provider_derived_from_full_external_id_prefix()
    {
        var (rows, errors) = ParseIds("osm_10771425770", "prod_r_005870abd55c", "pilot_p_41eb5f3d1e1a");
        Assert.Empty(errors);
        Assert.Equal(["osm", "prod_r", "pilot_p"], rows.Select(r => r.DataProvider));
    }

    /// <summary>Tiền tố lạ (kể cả gần giống, hoặc chỉ có tiền tố) thì báo lỗi dòng, không đoán.</summary>
    [Theory]
    [InlineData("prod_005870abd55c")]
    [InlineData("pilot_41eb5f3d1e1a")]
    [InlineData("osmx_1")]
    [InlineData("OSM_1")]
    [InlineData("osm_")]
    [InlineData("google_123")]
    public void Unknown_external_id_prefix_is_row_error(string id)
    {
        var (rows, errors) = ParseIds(id);
        Assert.Empty(rows);
        Assert.Contains(errors.Single().Errors, m => m.StartsWith("Không xác định được nguồn dữ liệu") && m.Contains("data_provider"));
    }

    /// <summary>Cột data_provider có giá trị thì dùng giá trị đó (chữ thường), kể cả khi tiền tố external_id gợi ý nguồn khác.</summary>
    [Fact]
    public void Data_provider_column_wins_and_is_validated()
    {
        var (rows, errors) = PlaceImportParser.Parse(
            Header + ",data_provider\n"
            + "google_1,Quán,1 Đường A,10.7,106.7,Cà phê,Google_Maps\n"
            + "osm_2,Quán,1 Đường A,10.7,106.7,Cà phê,prod_r\n"
            + "osm_3,Quán,1 Đường A,10.7,106.7,Cà phê,\n"
            + "x_4,Quán,1 Đường A,10.7,106.7,Cà phê,có dấu\n"
            + $"x_5,Quán,1 Đường A,10.7,106.7,Cà phê,{new string('a', 51)}\n");
        Assert.Equal(["google_maps", "prod_r", "osm"], rows.Select(r => r.DataProvider));
        Assert.Equal([5, 6], errors.Select(e => e.Line));
        Assert.All(errors, e => Assert.Contains(e.Errors, m => m.StartsWith("data_provider")));
    }

    [Fact]
    public void Missing_required_column_rejects_whole_file() =>
        Assert.Contains("lat", Assert.Throws<FormatException>(() => PlaceImportParser.Parse("external_id,name,address,lng,category\nx,a,b,1,c\n")).Message);

    [Fact]
    public void Unclosed_quote_rejects_whole_file() =>
        Assert.Throws<FormatException>(() => Csv.Parse("a,b\n\"x,y\n"));

    [Fact]
    public void Crlf_and_bom_handled()
    {
        var records = Csv.Parse("﻿a,b\r\n1,\"2\r\n3\"\r\n");
        Assert.Equal(2, records.Count);
        Assert.Equal("2\r\n3", records[1].Fields[1]);
    }
}
