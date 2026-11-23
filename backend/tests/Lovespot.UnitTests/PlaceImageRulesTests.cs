using Lovespot.Business.Places;
using Lovespot.DataAccess.External;

namespace Lovespot.UnitTests;

/// <summary>BR-PLC-24: key ảnh, loại file, kích thước, ghép URL hiển thị.</summary>
public class PlaceImageRulesTests
{
    private static readonly Guid Place = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    [Theory]
    [InlineData("image/jpeg", "jpg")]
    [InlineData("image/png", "png")]
    [InlineData("image/webp", "webp")]
    public void Key_is_places_placeId_uuid_ext_without_user_file_name(string type, string ext)
    {
        var key = PlaceImageRules.NewKey(Place, type);
        Assert.Matches($@"^places/{Place}/[0-9a-f]{{32}}\.{ext}$", key);
        Assert.Equal(type, PlaceImageRules.ContentTypeOfKey(Place, key));
        Assert.NotEqual(key, PlaceImageRules.NewKey(Place, type));
    }

    [Theory]
    [InlineData("places/0f8fad5b-d9cb-469f-a165-70867728950e/../x.png")]
    [InlineData("places/11111111-1111-1111-1111-111111111111/0123456789abcdef0123456789abcdef.png")] // quán khác
    [InlineData("places/0f8fad5b-d9cb-469f-a165-70867728950e/anh-cua-toi.png")]                      // tên file người dùng
    [InlineData("places/0f8fad5b-d9cb-469f-a165-70867728950e/0123456789abcdef0123456789abcdef.gif")]
    [InlineData("other/0f8fad5b-d9cb-469f-a165-70867728950e/0123456789abcdef0123456789abcdef.png")]
    [InlineData(null)]
    public void Foreign_or_malformed_keys_are_rejected(string? key) => Assert.Null(PlaceImageRules.ContentTypeOfKey(Place, key));

    [Theory]
    [InlineData("image/png", 1, true, true)]
    [InlineData("image/webp", 5 * 1024 * 1024, true, true)]
    [InlineData("image/png", 5 * 1024 * 1024 + 1, true, false)]
    [InlineData("image/png", 0, true, false)]
    [InlineData("image/gif", 100, true, false)]
    [InlineData("image/svg+xml", 100, true, false)]
    [InlineData("image/png", 100, false, false)]   // chưa xác nhận quyền sử dụng ảnh
    public void Upload_request_rules(string type, long size, bool rights, bool valid) =>
        Assert.Equal(valid, new CreateImageUploadRequestValidator().Validate(new CreateImageUploadRequest(type, size, rights)).IsValid);

    [Theory]
    [InlineData("https://d111.cloudfront.net", "places/a/b.png", "https://d111.cloudfront.net/places/a/b.png")]
    [InlineData("https://d111.cloudfront.net/", "places/a/b.png", "https://d111.cloudfront.net/places/a/b.png")]
    [InlineData("/api/dev/media", "places/a/b.png", "/api/dev/media/places/a/b.png")]
    [InlineData("https://d111.cloudfront.net", "https://example.com/old.jpg", "https://example.com/old.jpg")] // URL cũ giữ nguyên
    public void Display_url_joins_media_base_url_for_stored_keys_only(string baseUrl, string stored, string expected) =>
        Assert.Equal(expected, new MediaUrls(new MediaOptions { BaseUrl = baseUrl }).Resolve(stored));
}
