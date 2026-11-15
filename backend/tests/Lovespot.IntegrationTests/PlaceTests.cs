using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Địa điểm, đăng ký Shop (UC-PLC).</summary>
[Collection(ApiCollection.Name)]
public sealed class PlaceTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<int> Category() => ApiFixture.ScalarAsync<int>("select id from categories order by id limit 1");

    /// <summary>Tài khoản Shop đã tạo (bước 1 của BR-PLC-11), chưa đăng ký nhận địa điểm.</summary>
    private async Task<Who> ShopAccount(string name)
    {
        var sub = ApiClient.Run(name);
        var email = $"{sub}@test.lovespot";
        var token = await _api.Token(sub, email);
        var account = (await _api.Post("/api/shop/account", token, new { fullName = $"T chủ {name}", policyVersion = "dev-1" })).Ok();
        return new Who(token, Guid.Parse(account["userId"].GetString()!), sub, email);
    }

    /// <summary>BR-PLC-02: Member đề xuất địa điểm, chờ duyệt và chỉ hiện sau khi Staff duyệt.</summary>
    [Fact]
    public async Task BR_PLC_02_proposed_place_visible_only_after_staff_approval()
    {
        var m = await _api.Member("plc02");
        var id = (await _api.Post("/api/place-proposals", m.Token, new { name = "Quán plc02", address = "1", lat = 10.7, lng = 106.7, categoryId = await Category() })).Ok().Id;

        (await _api.Get($"/api/places/{id}")).FailsWith("PLC_NOT_FOUND");
        Assert.DoesNotContain((await _api.Get("/api/places?q=plc02")).Ok()["items"].EnumerateArray(), p => p.GetProperty("id").GetString() == id);

        (await _api.Post($"/api/admin/place-proposals/{id}/approve", (await _api.Staff()).Token)).Ok();
        (await _api.Get($"/api/places/{id}")).Ok();
        (await _api.Post($"/api/admin/place-proposals/{id}/approve", (await _api.Staff()).Token)).FailsWith("PLC_PROPOSAL_NOT_PENDING");
    }

    /// <summary>
    /// BR-PLC-03, BR-PLC-04, BR-PLC-09: đơn chờ duyệt giữ địa điểm, Shop khác không nhận được; Admin từ chối (bắt buộc lý do) thì
    /// địa điểm mở lại; đã duyệt thì giữ địa điểm.
    /// </summary>
    [Fact]
    public async Task BR_PLC_03_BR_PLC_04_BR_PLC_09_pending_registration_holds_place_until_rejected()
    {
        var m = await _api.Member("plc09-m");
        var place = await _api.Place(m, "Quán plc09");
        var first = await ShopAccount("plc09-a");
        var second = await ShopAccount("plc09-b");
        var third = await ShopAccount("plc09-c");
        var admin = await _api.Admin();

        var shopA = (await _api.Post("/api/shop/registration", first.Token, new { placeId = place, businessName = "A", licenseNo = "GP-A" })).Ok().Id;
        (await _api.Post("/api/shop/registration", second.Token, new { placeId = place, businessName = "B", licenseNo = "GP-B" })).FailsWith("PLC_PLACE_TAKEN");

        Assert.Equal(400, (await _api.Post($"/api/admin/shops/{shopA}/reject", admin.Token, new { reason = "" })).Status);
        (await _api.Post($"/api/admin/shops/{shopA}/reject", admin.Token, new { reason = "Giấy phép không khớp" })).Ok();

        var shopB = (await _api.Post("/api/shop/registration", second.Token, new { placeId = place, businessName = "B", licenseNo = "GP-B" })).Ok().Id;
        (await _api.Post($"/api/admin/shops/{shopB}/approve", admin.Token)).Ok();
        (await _api.Post("/api/shop/registration", third.Token, new { placeId = place, businessName = "C", licenseNo = "GP-C" })).FailsWith("PLC_PLACE_TAKEN");
        Assert.Equal(1, await ApiClient.Count("select count(*) from shops where place_id = @p and status = 'approved'", ("p", place)));
    }

    /// <summary>BR-PLC-14, BR-PLC-05: Shop chờ duyệt cấu hình cọc được nhưng chưa nhận đặt chỗ; duyệt xong mới nhận đặt chỗ, cọc áp dụng.</summary>
    [Fact]
    public async Task BR_PLC_14_BR_PLC_05_pending_shop_configures_deposit_but_takes_bookings_only_after_approval()
    {
        var m = await _api.Member("plc14-m");
        var place = await _api.Place(m, "Quán plc14");
        var owner = await ShopAccount("plc14-s");
        var shopId = (await _api.Post("/api/shop/registration", owner.Token, new { placeId = place, businessName = "S", licenseNo = "GP-1" })).Ok().Id;

        var deposit = (await _api.Put("/api/shop/deposit", owner.Token, new { depositRequired = true, depositType = "per_booking", depositAmount = 50000 })).Ok();
        Assert.Equal("pending", deposit["status"].GetString());
        Assert.False((await _api.Get($"/api/places/{place}")).Ok()["bookable"].GetBoolean());
        (await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 })).Fails(404, "BKG_SHOP_NOT_FOUND");

        (await _api.Post($"/api/admin/shops/{shopId}/approve", (await _api.Admin()).Token)).Ok();
        Assert.True((await _api.Get($"/api/places/{place}")).Ok()["bookable"].GetBoolean());
        var booking = (await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 })).Ok().Id;
        Assert.Equal(50000, await ApiFixture.ScalarAsync<int>("select deposit_amount from bookings where id = @b", ("b", Guid.Parse(booking))));
    }

    /// <summary>BR-PLC-13: lọc nhiều tag thì chỉ hiện quán có tất cả các tag.</summary>
    [Fact]
    public async Task BR_PLC_13_filter_by_several_tags_requires_all()
    {
        var tags = (await _api.Get("/api/place-tags")).Ok().Body.EnumerateArray().Select(t => t.GetProperty("id").GetInt32()).Take(2).ToArray();
        Assert.True(tags.Length == 2, "Cần ít nhất 2 tag trong seed.");
        var m = await _api.Member("plc13");
        var both = await _api.Place(m, "Quán plc13 cả hai");
        var one = await _api.Place(m, "Quán plc13 một");
        var staff = await _api.Staff();
        (await _api.Patch($"/api/admin/places/{both}", staff.Token, new { tagIds = tags })).Ok();
        (await _api.Patch($"/api/admin/places/{one}", staff.Token, new { tagIds = tags[..1] })).Ok();

        var ids = (await _api.Get($"/api/places?q=plc13&tagIds={tags[0]}&tagIds={tags[1]}")).Ok()["items"].EnumerateArray()
            .Select(p => Guid.Parse(p.GetProperty("id").GetString()!)).ToList();

        Assert.Equal([both], ids);
        Assert.Equal(2, (await _api.Get($"/api/places?q=plc13&tagIds={tags[0]}")).Ok()["items"].GetArrayLength());
    }

    /// <summary>BR-PLC-19: sao trung bình, số đánh giá chỉ tính bài review đang hiển thị; chưa có review thì chưa có sao.</summary>
    [Fact]
    public async Task BR_PLC_19_rating_from_visible_reviews_only()
    {
        var a = await _api.Member("plc19-a");
        var b = await _api.Member("plc19-b");
        var place = await _api.Place(a, "Quán plc19");

        var empty = (await _api.Get($"/api/places/{place}")).Ok();
        Assert.Equal((System.Text.Json.JsonValueKind.Null, 0), (empty["averageRating"].ValueKind, empty["reviewCount"].GetInt32()));

        (await _api.Post("/api/posts", a.Token, new { postType = "review", rating = 5, placeId = place, content = "ngon" })).Ok();
        var three = (await _api.Post("/api/posts", b.Token, new { postType = "review", rating = 3, placeId = place, content = "tạm" })).Ok().Id;
        (await _api.Post("/api/posts", b.Token, new { postType = "recommend", placeId = place, content = "nên thử" })).Ok();

        var two = (await _api.Get($"/api/places/{place}")).Ok();
        Assert.Equal((4m, 2), (two["averageRating"].GetDecimal(), two["reviewCount"].GetInt32()));

        Assert.Equal(204, (await _api.Delete($"/api/posts/{three}", b.Token)).Status);
        var one = (await _api.Get($"/api/places/{place}")).Ok();
        Assert.Equal((5m, 1), (one["averageRating"].GetDecimal(), one["reviewCount"].GetInt32()));
    }
}
