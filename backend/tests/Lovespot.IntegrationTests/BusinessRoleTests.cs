using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// Vai trò kiểm ở lớp Business, gọi bằng dữ liệu hợp lệ. Ma trận phân quyền (AuthorizationMatrixTests) gửi thân "[]" nên các API có
/// thân dừng ở bước kiểm dữ liệu, chưa tới bước kiểm vai trò; ở đây gọi đúng như web gọi và kiểm mã lỗi của module.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class BusinessRoleTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private sealed record Ctx(Who Target, Guid ShopId, Guid PlaceId, string Post, string Comment, int Love, int Category);

    private static readonly object Area = new { minLat = 10.69, maxLat = 10.71, minLng = 106.69, maxLng = 106.71 };

    private async Task<Ctx> SetUp(string name)
    {
        var target = await _api.Member($"{name}-t", female: true);
        var author = await _api.Member($"{name}-a");
        var (_, shopId, placeId) = await _api.Shop($"{name}-s");
        var post = (await _api.Post("/api/posts", author.Token, new { postType = "recommend", placeId, content = "ngon" })).Ok().Id;
        var comment = (await _api.Post($"/api/posts/{post}/comments", author.Token, new { content = "ừ" })).Ok().Id;
        return new Ctx(target, shopId, placeId, post, comment,
            await ApiFixture.ScalarAsync<int>("select id from reaction_types where code = 'love'"),
            await ApiFixture.ScalarAsync<int>("select id from categories order by id limit 1"));
    }

    /// <summary>Chức năng của Member: (mô tả, verb, path, thân, mã lỗi khi Staff/Admin gọi).</summary>
    private static IEnumerable<(string Name, string Verb, string Path, object? Body, string StaffCode)> MemberFeatures(Ctx c) =>
    [
        ("quẹt", "POST", "/api/matching/swipes", new { toUserId = c.Target.Id, action = "like" }, "MAT_MEMBER_ONLY"),
        ("kết nối", "POST", "/api/connections", new { userId = c.Target.Id }, "MAT_MEMBER_ONLY"),
        ("mời Couple", "POST", "/api/couples/invitations", new { userId = c.Target.Id }, "MAT_MEMBER_ONLY"),
        ("follow người", "PUT", $"/api/follows/users/{c.Target.Id}", null, "MAT_MEMBER_ONLY"),
        ("follow Shop", "PUT", $"/api/follows/shops/{c.ShopId}", null, "MAT_MEMBER_ONLY"),
        ("chặn", "PUT", $"/api/blocks/{c.Target.Id}", null, "MAT_ROLE_NOT_ALLOWED"),
        ("đăng bài", "POST", "/api/posts", new { postType = "recommend", placeId = c.PlaceId, content = "x" }, "SOC_ROLE_NOT_ALLOWED"),
        ("bình luận", "POST", $"/api/posts/{c.Post}/comments", new { content = "x" }, "SOC_ROLE_NOT_ALLOWED"),
        ("reaction bài", "PUT", $"/api/posts/{c.Post}/reaction", new { reactionTypeId = c.Love }, "SOC_MEMBER_ONLY"),
        ("reaction bình luận", "PUT", $"/api/comments/{c.Comment}/reaction", new { reactionTypeId = c.Love }, "SOC_MEMBER_ONLY"),
        ("lưu bài", "PUT", $"/api/me/saved-posts/{c.Post}", null, "SOC_MEMBER_ONLY"),
        ("lưu địa điểm", "PUT", $"/api/me/saved-places/{c.PlaceId}", null, "PLC_MEMBER_ONLY"),
        ("đặt chỗ", "POST", "/api/bookings", new { shopId = c.ShopId, bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 }, "BKG_MEMBER_ONLY"),
        ("báo cáo", "POST", "/api/reports", new { targetType = "user", targetId = c.Target.Id, reason = "x" }, "MOD_ROLE_NOT_ALLOWED"),
        ("đề xuất địa điểm", "POST", "/api/place-proposals", new { name = "x", address = "1", lat = 10.7, lng = 106.7, categoryId = c.Category }, "PLC_PROPOSE_NOT_ALLOWED"),
        ("AI gợi ý", "POST", "/api/ai/place-suggestions", new { area = Area }, "AI_MEMBER_ONLY"),
        ("lưu plan", "POST", "/api/plans", new { title = "x", items = new[] { new { placeId = c.PlaceId } } }, "AI_MEMBER_ONLY"),
        ("nhắn người", "POST", "/api/conversations/direct", new { userId = c.Target.Id }, "MSG_ROLE_NOT_ALLOWED"),
        ("nhắn Shop", "POST", "/api/conversations/shop", new { shopId = c.ShopId }, "MSG_ROLE_NOT_ALLOWED"),
    ];

    /// <summary>Staff, Admin dùng web quản trị, không dùng chức năng của Member ở web người dùng (docs/authorization-matrix.md, B3).</summary>
    [Fact]
    public async Task Staff_and_admin_are_blocked_from_member_features_by_business_layer()
    {
        var c = await SetUp("role-st");
        var failures = new List<string>();
        foreach (var who in new[] { await _api.Staff(), await _api.Admin() })
        {
            foreach (var (name, verb, path, body, code) in MemberFeatures(c))
            {
                var r = await _api.Send(new HttpMethod(verb), path, who.Token, body);
                if (r.Status != 403 || r.Code != code)
                {
                    failures.Add($"{who.Sub} {name} ({verb} {path}): mong đợi 403 {code}, nhận {r.Status} {r.Code}");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>Shop không ghép đôi, kết nối, Couple (BR-ACC-05), không dùng AI hay lưu plan (BR-AI-11), không đặt chỗ, không follow.</summary>
    [Fact]
    public async Task BR_ACC_05_BR_AI_11_shop_is_blocked_from_member_only_features()
    {
        var c = await SetUp("role-shop");
        var (shop, _, _) = await _api.Shop("role-shop-x");

        (await _api.Post("/api/matching/swipes", shop.Token, new { toUserId = c.Target.Id, action = "like" })).Fails(403, "MAT_MEMBER_ONLY");
        (await _api.Post("/api/connections", shop.Token, new { userId = c.Target.Id })).Fails(403, "MAT_MEMBER_ONLY");
        (await _api.Post("/api/couples/invitations", shop.Token, new { userId = c.Target.Id })).Fails(403, "MAT_MEMBER_ONLY");
        (await _api.Put($"/api/follows/users/{c.Target.Id}", shop.Token)).Fails(403, "MAT_MEMBER_ONLY");
        (await _api.Post("/api/ai/place-suggestions", shop.Token, new { area = Area })).Fails(403, "AI_SHOP_NOT_ALLOWED");
        (await _api.Post("/api/plans", shop.Token, new { title = "x", items = new[] { new { placeId = c.PlaceId } } })).Fails(403, "AI_SHOP_NOT_ALLOWED");
        (await _api.Post("/api/bookings", shop.Token, new { shopId = c.ShopId, bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 })).Fails(403, "BKG_MEMBER_ONLY");
        (await _api.Put($"/api/posts/{c.Post}/reaction", shop.Token, new { reactionTypeId = c.Love })).Fails(403, "SOC_MEMBER_ONLY");
        (await _api.Post("/api/conversations/direct", shop.Token, new { userId = c.Target.Id })).Fails(403, "MSG_MEMBER_ONLY");
    }

    /// <summary>
    /// BR-SOC-15: Shop chỉ đăng shop_intro và repost; không review (kể cả không chấm sao, BR-SOC-02), không recommend, kể cả về quán
    /// khác hay quán của mình.
    /// </summary>
    [Fact]
    public async Task BR_SOC_15_shop_cannot_post_review_or_recommend()
    {
        var c = await SetUp("role-rate");
        var (shop, _, ownPlace) = await _api.Shop("role-rate-x");
        var before = await ApiClient.Count("select count(*) from posts where user_id = @u", ("u", shop.Id));

        foreach (var place in new[] { c.PlaceId, ownPlace })
        {
            (await _api.Post("/api/posts", shop.Token, new { postType = "review", rating = 5, placeId = place, content = "x" })).Fails(403, "SOC_POST_TYPE_NOT_ALLOWED");
            (await _api.Post("/api/posts", shop.Token, new { postType = "recommend", placeId = place, content = "x" })).Fails(403, "SOC_POST_TYPE_NOT_ALLOWED");
            (await _api.Post("/api/posts", shop.Token, new { postType = "review", placeId = place, content = "x" })).Fails(403, "SOC_POST_TYPE_NOT_ALLOWED");
        }

        Assert.Equal(before, await ApiClient.Count("select count(*) from posts where user_id = @u", ("u", shop.Id)));
    }

    /// <summary>BR-SOC-15: Shop đăng được shop_intro, gắn quán của mình (BR-PLC-06).</summary>
    [Fact]
    public async Task BR_SOC_15_shop_can_post_shop_intro()
    {
        var (shop, shopId, ownPlace) = await _api.Shop("role-intro-x");

        var intro = Guid.Parse((await _api.Post("/api/posts", shop.Token, new { postType = "shop_intro", content = "Quán mới mở" })).Ok().Id);
        Assert.Equal(ownPlace, await ApiFixture.ScalarAsync<Guid>("select place_id from posts where id = @p", ("p", intro)));
        Assert.Equal(shopId, await ApiFixture.ScalarAsync<Guid>("select shop_id from posts where id = @p", ("p", intro)));
    }

    /// <summary>BR-SOC-15: Shop đăng được repost, dưới danh nghĩa quán; tác giả bài gốc nhận thông báo repost (BR-SOC-13).</summary>
    [Fact]
    public async Task BR_SOC_15_shop_can_repost()
    {
        var c = await SetUp("role-repost");
        var (shop, shopId, _) = await _api.Shop("role-repost-x");
        var author = await ApiFixture.ScalarAsync<Guid>("select user_id from posts where id = @p", ("p", Guid.Parse(c.Post)));
        var before = await ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'repost'", ("u", author));

        var repost = Guid.Parse((await _api.Post("/api/posts", shop.Token, new { postType = "repost", originalPostId = c.Post, content = "Cảm ơn bạn" })).Ok().Id);

        Assert.Equal(shopId, await ApiFixture.ScalarAsync<Guid>("select shop_id from posts where id = @p", ("p", repost)));
        Assert.Equal(before + 1, await ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = 'repost'", ("u", author)));
    }

    /// <summary>BR-SOC-02, BR-SOC-15: Member không đăng shop_intro.</summary>
    [Fact]
    public async Task BR_SOC_15_member_cannot_post_shop_intro()
    {
        var m = await _api.Member("role-intro-m");
        (await _api.Post("/api/posts", m.Token, new { postType = "shop_intro", content = "x" })).Fails(403, "SOC_POST_TYPE_NOT_ALLOWED");
    }

    /// <summary>Việc Shop được làm: chặn khách (BR-MAT-24), đề xuất địa điểm (BR-PLC-08), báo cáo, bình luận.</summary>
    [Fact]
    public async Task BR_MAT_24_BR_PLC_08_shop_can_block_propose_report_and_comment()
    {
        var c = await SetUp("role-shopok");
        var (shop, _, _) = await _api.Shop("role-shopok-x");

        (await _api.Put($"/api/blocks/{c.Target.Id}", shop.Token)).Ok();
        (await _api.Post("/api/place-proposals", shop.Token, new { name = "Quán role-shopok", address = "1", lat = 10.7, lng = 106.7, categoryId = c.Category })).Ok();
        (await _api.Post($"/api/posts/{c.Post}/comments", shop.Token, new { content = "Cảm ơn bạn" })).Ok();
        var other = await _api.Member("role-shopok-r");
        (await _api.Post("/api/reports", shop.Token, new { targetType = "user", targetId = other.Id, reason = "Đặt chỗ không đến" })).Ok();
    }
}
