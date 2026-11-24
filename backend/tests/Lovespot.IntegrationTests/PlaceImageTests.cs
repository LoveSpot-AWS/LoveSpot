using System.Net;
using System.Net.Http.Headers;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// UC-PLC-10, BR-PLC-24: ảnh quán qua kho ảnh (bản giả Media:Storage = Fake của Development thay cho S3: link tải lên là
/// /api/dev/media/…?token=…), BR-PLC-20: quán nổi bật ưu tiên quán có ảnh thật.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlaceImageTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);
    private readonly HttpClient _raw = fixture.CreateClient();

    // PNG 1x1 (67 byte).
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static string Admin(Guid place) => $"/api/admin/places/{place}/images";

    private async Task<HttpStatusCode> PutFile(string uploadUrl, byte[] body, string contentType)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, uploadUrl) { Content = new ByteArrayContent(body) };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var resp = await _raw.SendAsync(req);
        return resp.StatusCode;
    }

    private async Task<HttpStatusCode> GetFile(string url)
    {
        using var resp = await _raw.GetAsync(url);
        return resp.StatusCode;
    }

    /// <summary>Đủ ba bước: xin link, PUT, xác nhận. Trả danh sách ảnh sau khi thêm.</summary>
    private async Task<Res> Upload(string basePath, string token, byte[]? body = null, string type = "image/png")
    {
        body ??= Png;
        var upload = (await _api.Post($"{basePath}/uploads", token, new { contentType = type, size = body.Length, rightsConfirmed = true })).Ok();
        Assert.Equal(HttpStatusCode.OK, await PutFile(upload["uploadUrl"].GetString()!, body, type));
        return await _api.Post(basePath, token, new { key = upload["key"].GetString(), size = body.Length, rightsConfirmed = true });
    }

    /// <summary>
    /// BR-PLC-24: phải xác nhận quyền dùng ảnh; xác nhận khi chưa tải lên thì báo lỗi; file khác loại hoặc khác kích thước đã khai thì
    /// bị xóa khỏi kho, không ghi; xong thì ảnh hiện ở trang quán và thẻ quán (URL ghép Media:BaseUrl), không còn là ảnh minh họa.
    /// </summary>
    [Fact]
    public async Task BR_PLC_24_upload_needs_rights_confirmation_real_object_and_matching_size()
    {
        var staff = await _api.Staff();
        var place = await _api.Place(await _api.Member("img-flow"), $"Quán {ApiClient.Run("img-flow")}");

        (await _api.Post($"{Admin(place)}/uploads", staff.Token, new { contentType = "image/png", size = Png.Length, rightsConfirmed = false }))
            .Fails(400, "VALIDATION_FAILED");
        var upload = (await _api.Post($"{Admin(place)}/uploads", staff.Token, new { contentType = "image/png", size = Png.Length, rightsConfirmed = true })).Ok();
        var key = upload["key"].GetString()!;
        Assert.Matches($"^places/{place}/[0-9a-f]{{32}}\\.png$", key);
        Assert.Equal("image/png", upload["contentType"].GetString());

        (await _api.Post(Admin(place), staff.Token, new { key, size = Png.Length, rightsConfirmed = true })).FailsWith("PLC_IMAGE_NOT_UPLOADED");
        (await _api.Post(Admin(place), staff.Token, new { key, size = Png.Length, rightsConfirmed = false })).Fails(400, "VALIDATION_FAILED");

        // Như presigned URL của S3: sai Content-Type hoặc sai token thì kho ảnh từ chối.
        var url = upload["uploadUrl"].GetString()!;
        Assert.Equal(HttpStatusCode.Forbidden, await PutFile(url, Png, "image/jpeg"));
        Assert.Equal(HttpStatusCode.Forbidden, await PutFile(url.Replace("token=", "token=x"), Png, "image/png"));
        Assert.Equal(HttpStatusCode.OK, await PutFile(url, Png, "image/png"));

        // Khai sai kích thước: object bị xóa, không ghi place_images.
        (await _api.Post(Admin(place), staff.Token, new { key, size = Png.Length + 1, rightsConfirmed = true })).FailsWith("PLC_IMAGE_MISMATCH");
        Assert.Equal(HttpStatusCode.NotFound, await GetFile($"/api/dev/media/{key}"));
        Assert.Empty((await _api.Get(Admin(place), staff.Token)).Ok().Body.EnumerateArray());

        var list = (await Upload(Admin(place), staff.Token)).Ok().Body.EnumerateArray().ToList();
        var image = Assert.Single(list);
        var imageUrl = image.GetProperty("url").GetString()!;
        Assert.Matches($"^/api/dev/media/places/{place}/[0-9a-f]{{32}}\\.png$", imageUrl);
        Assert.Equal(0, image.GetProperty("sortOrder").GetInt32());
        Assert.Equal(HttpStatusCode.OK, await GetFile(imageUrl));

        // Trang quán, thẻ quán dùng ảnh thật.
        Assert.Equal([imageUrl], (await _api.Get($"/api/places/{place}")).Ok()["images"].EnumerateArray().Select(i => i.GetString()));
        Assert.Equal(1, await ApiClient.Count("select count(*) from place_images where place_id = @p and url like 'places/%'", ("p", place)));

        // Key của quán khác, hoặc key đã xác nhận rồi.
        var other = await _api.Place(await _api.Member("img-flow-2"), $"Quán {ApiClient.Run("img-flow-2")}");
        var stored = await ApiFixture.ScalarAsync<string>("select url from place_images where place_id = @p", ("p", place));
        (await _api.Post(Admin(other), staff.Token, new { key = stored, size = Png.Length, rightsConfirmed = true })).FailsWith("PLC_IMAGE_KEY_INVALID");
        (await _api.Post(Admin(place), staff.Token, new { key = stored, size = Png.Length, rightsConfirmed = true })).Fails(409, "PLC_IMAGE_ALREADY_CONFIRMED");
    }

    /// <summary>BR-PLC-24: chỉ JPG, PNG, WebP; tối đa 5 MB; tối đa 10 ảnh mỗi quán.</summary>
    [Fact]
    public async Task BR_PLC_24_type_size_and_count_limits()
    {
        var staff = await _api.Staff();
        var place = await _api.Place(await _api.Member("img-limit"), $"Quán {ApiClient.Run("img-limit")}");

        (await _api.Post($"{Admin(place)}/uploads", staff.Token, new { contentType = "image/gif", size = 10, rightsConfirmed = true })).Fails(400, "VALIDATION_FAILED");
        (await _api.Post($"{Admin(place)}/uploads", staff.Token, new { contentType = "image/jpeg", size = 5 * 1024 * 1024 + 1, rightsConfirmed = true })).Fails(400, "VALIDATION_FAILED");
        (await _api.Post($"{Admin(place)}/uploads", staff.Token, new { contentType = "image/webp", size = 5 * 1024 * 1024, rightsConfirmed = true })).Ok();

        for (var i = 0; i < 10; i++)
        {
            (await Upload(Admin(place), staff.Token, type: i % 2 == 0 ? "image/png" : "image/webp")).Ok();
        }

        (await _api.Post($"{Admin(place)}/uploads", staff.Token, new { contentType = "image/png", size = Png.Length, rightsConfirmed = true })).FailsWith("PLC_IMAGE_LIMIT");
        Assert.Equal(10, await ApiClient.Count("select count(*) from place_images where place_id = @p", ("p", place)));
    }

    /// <summary>
    /// BR-PLC-24: đổi thứ tự (ảnh đầu là ảnh đại diện), xóa ảnh (xóa cả object trong kho, thứ tự dồn lại); mọi lần thêm, đổi thứ tự,
    /// xóa đều có nhật ký kèm người thực hiện và lý do.
    /// </summary>
    [Fact]
    public async Task BR_PLC_24_reorder_delete_and_audit()
    {
        var staff = await _api.Staff();
        var place = await _api.Place(await _api.Member("img-order"), $"Quán {ApiClient.Run("img-order")}");
        for (var i = 0; i < 3; i++)
        {
            (await Upload(Admin(place), staff.Token)).Ok();
        }

        var ids = (await _api.Get(Admin(place), staff.Token)).Ok().Body.EnumerateArray().Select(i => i.GetProperty("id").GetString()!).ToList();
        (await _api.Put($"{Admin(place)}/order", staff.Token, new { imageIds = new[] { ids[2], ids[0] } })).FailsWith("PLC_IMAGE_ORDER_INVALID");
        (await _api.Put($"{Admin(place)}/order", staff.Token, new { imageIds = new[] { ids[2], ids[0], ids[0] } })).FailsWith("PLC_IMAGE_ORDER_INVALID");
        var reordered = (await _api.Put($"{Admin(place)}/order", staff.Token, new { imageIds = new[] { ids[2], ids[0], ids[1] } })).Ok();
        Assert.Equal([ids[2], ids[0], ids[1]], reordered.Body.EnumerateArray().Select(i => i.GetProperty("id").GetString()));
        var cover = reordered.Body[0].GetProperty("url").GetString()!;
        Assert.Equal(cover, (await _api.Get($"/api/places/{place}")).Ok()["images"][0].GetString());

        var removedUrl = reordered.Body[1].GetProperty("url").GetString()!;
        var after = (await _api.Delete($"{Admin(place)}/{ids[0]}", staff.Token)).Ok().Body.EnumerateArray().ToList();
        Assert.Equal([ids[2], ids[1]], after.Select(i => i.GetProperty("id").GetString()));
        Assert.Equal([0, 1], after.Select(i => i.GetProperty("sortOrder").GetInt32()));
        Assert.Equal(HttpStatusCode.NotFound, await GetFile(removedUrl));
        (await _api.Delete($"{Admin(place)}/{ids[0]}", staff.Token)).Fails(404, "PLC_IMAGE_NOT_FOUND");

        var logs = new List<(string Action, string? Reason)>();
        await using (var conn = new Npgsql.NpgsqlConnection(ApiFixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new Npgsql.NpgsqlCommand(
                "select action, reason from audit_logs where table_name = 'place_images' and actor_id = @a "
                + "and (new_data->>'place_id' = @p or old_data->>'place_id' = @p) order by id", conn);
            cmd.Parameters.AddWithValue("a", staff.Id);
            cmd.Parameters.AddWithValue("p", place.ToString());
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                logs.Add((reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1)));
            }
        }

        var dump = string.Join(" | ", logs.Select(l => $"{l.Action}: {l.Reason ?? "<null>"}"));
        Assert.True(3 == logs.Count(l => l.Action == "insert" && (l.Reason ?? "").Contains("có quyền sử dụng")), dump);
        Assert.True(logs.Any(l => l.Action == "update" && (l.Reason ?? "").StartsWith("Đổi thứ tự ảnh quán")), dump);
        Assert.True(logs.Any(l => l.Action == "delete" && l.Reason == "Xóa ảnh quán"), dump);
    }

    /// <summary>
    /// BR-PLC-24, BR-PLC-15: Staff, Admin mọi quán; Shop đã duyệt chỉ quán của mình (đường /api/shop/place/images); Member, Shop
    /// chưa duyệt không được. Sửa quán không còn nhận danh sách URL ảnh.
    /// </summary>
    [Fact]
    public async Task BR_PLC_24_who_can_manage_images()
    {
        var member = await _api.Member("img-who");
        var place = await _api.Place(member, $"Quán {ApiClient.Run("img-who")}");
        (await _api.Get(Admin(place), member.Token)).Fails(403);
        (await _api.Get(Admin(Guid.NewGuid()), (await _api.Staff()).Token)).Fails(404, "PLC_NOT_FOUND");
        (await Upload(Admin(place), (await _api.Admin()).Token)).Ok();

        var (owner, shopId, shopPlace) = await _api.Shop("img-shop");
        var mine = (await Upload("/api/shop/place/images", owner.Token)).Ok().Body.EnumerateArray().ToList();
        Assert.Single(mine);
        Assert.StartsWith($"/api/dev/media/places/{shopPlace}/", mine[0].GetProperty("url").GetString());
        // Shop không đụng được quán khác qua đường của Staff.
        (await _api.Get(Admin(place), owner.Token)).Fails(403);

        await ApiFixture.ExecuteAsync("update shops set status = 'pending' where id = @s", ("s", shopId));
        (await _api.Get("/api/shop/place/images", owner.Token)).Fails(403, "PLC_SHOP_NOT_APPROVED");
        await ApiFixture.ExecuteAsync("update shops set status = 'approved' where id = @s", ("s", shopId));

        (await _api.Patch($"/api/admin/places/{place}", (await _api.Staff()).Token, new { imageUrls = new[] { "https://example.com/a.jpg" } }))
            .Fails(400, "VALIDATION_FAILED");
        (await _api.Patch("/api/shop/place", owner.Token, new { imageUrls = new[] { "https://example.com/a.jpg" } })).Fails(400, "VALIDATION_FAILED");
    }

    /// <summary>
    /// BR-PLC-24 (24/11/2026): Member đề xuất quán mới không gửi kèm ảnh; ảnh được thêm sau khi quán được duyệt. Request cũ còn gửi
    /// imageUrls (kể cả mảng rỗng) bị từ chối 400 kèm lý do, không tạo quán; không gửi thì đề xuất bình thường, quán chưa có ảnh.
    /// </summary>
    [Fact]
    public async Task BR_PLC_24_place_proposal_rejects_image_urls()
    {
        var member = await _api.Member("img-prop");
        var name = $"Quán {ApiClient.Run("img-prop")}";
        var categoryId = await ApiFixture.ScalarAsync<int>("select id from categories order by id limit 1");
        object Proposal(object? imageUrls) => new { name, address = "1", lat = 10.7, lng = 106.7, categoryId, imageUrls };

        foreach (var urls in new object[] { new[] { "https://example.com/a.jpg" }, Array.Empty<string>() })
        {
            var res = (await _api.Post("/api/place-proposals", member.Token, Proposal(urls))).Fails(400, "VALIDATION_FAILED");
            Assert.Equal(
                Lovespot.Business.Places.ProposePlaceRequestValidator.ProposalImagesNotAllowed,
                res["errors"].GetProperty("ImageUrls")[0].GetString());
        }

        var (owner, _, _) = await _api.Shop("img-prop-shop");
        (await _api.Post("/api/place-proposals", owner.Token, Proposal(new[] { "https://example.com/b.jpg" }))).Fails(400, "VALIDATION_FAILED");
        Assert.Equal(0, await ApiClient.Count("select count(*) from places where name = @n", ("n", name)));

        var id = (await _api.Post("/api/place-proposals", member.Token, Proposal(null))).Ok().Id;
        Assert.Equal(0, await ApiClient.Count("select count(*) from place_images where place_id = @p", ("p", Guid.Parse(id))));
    }

    /// <summary>
    /// BR-PLC-20 (23/11/2026): trong các quán đủ điều kiện, quán có ảnh thật xếp trước. Quán có ảnh 1 lượt lưu đứng trước quán không
    /// ảnh 3 lượt lưu; với quán chưa có hoạt động (nhóm quán mới cập nhật), quán có ảnh cũng đứng trước.
    /// </summary>
    [Fact]
    public async Task BR_PLC_20_featured_places_with_real_images_first()
    {
        var staff = await _api.Staff();
        var proposer = await _api.Member("feat-p");
        var noImage = await _api.Place(proposer, $"Quán {ApiClient.Run("feat-a")}");
        var withImage = await _api.Place(proposer, $"Quán {ApiClient.Run("feat-b")}");
        (await Upload(Admin(withImage), staff.Token)).Ok();
        for (var i = 0; i < 3; i++)
        {
            (await _api.Put($"/api/me/saved-places/{noImage}", (await _api.Member($"feat-s{i}")).Token)).Ok();
        }

        (await _api.Put($"/api/me/saved-places/{withImage}", (await _api.Member("feat-s3")).Token)).Ok();

        var featured = (await _api.Get("/api/places/featured?limit=20")).Ok().Body.EnumerateArray().Select(p => p.GetProperty("id").GetString()).ToList();
        Assert.Contains(withImage.ToString(), featured);
        Assert.Contains(noImage.ToString(), featured);
        Assert.True(featured.IndexOf(withImage.ToString()) < featured.IndexOf(noImage.ToString()), string.Join(",", featured));

        // Nhóm quán mới cập nhật (không có hoạt động): quán có ảnh (tạo trước) vẫn trước quán không ảnh (tạo sau).
        var quietImage = await _api.Place(proposer, $"Quán {ApiClient.Run("feat-c")}");
        (await Upload(Admin(quietImage), staff.Token)).Ok();
        var quietNoImage = await _api.Place(proposer, $"Quán {ApiClient.Run("feat-d")}");
        var all = (await _api.Get("/api/places/featured?limit=20")).Ok().Body.EnumerateArray().Select(p => p.GetProperty("id").GetString()).ToList();
        Assert.Contains(quietImage.ToString(), all);
        var d = all.IndexOf(quietNoImage.ToString());
        Assert.True(d < 0 || all.IndexOf(quietImage.ToString()) < d, string.Join(",", all));
    }
}
