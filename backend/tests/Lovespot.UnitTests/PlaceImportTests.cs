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
