using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Thông báo (UC-NTF) và các quy tắc gửi thông báo: nhắc tên, đặt chỗ.</summary>
[Collection(ApiCollection.Name)]
public sealed class NotificationTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<int> Count(Who who, string type) =>
        ApiClient.Count("select count(*) from notifications where recipient_id = @u and type = @t", ("u", who.Id), ("t", type));

    private async Task<int> Unread(Who who) => (await _api.Get("/api/notifications/unread-count", who.Token)).Ok()["count"].GetInt32();

    /// <summary>Danh sách, số chưa đọc, đánh dấu đã đọc từng cái và tất cả; không đọc được thông báo của người khác; Staff không có thông báo.</summary>
    [Fact]
    public async Task Notifications_list_unread_count_and_mark_read()
    {
        var a = await _api.Member("ntf-a");
        var other = await _api.Member("ntf-o");
        foreach (var n in new[] { "ntf-f1", "ntf-f2", "ntf-f3" })
        {
            (await _api.Put($"/api/follows/users/{a.Id}", (await _api.Member(n)).Token)).Ok();
        }

        Assert.Equal(3, await Unread(a));
        var page = (await _api.Get("/api/notifications?limit=2", a.Token)).Ok();
        Assert.Equal(2, page["items"].GetArrayLength());
        var next = page["nextCursor"].GetString();
        Assert.NotNull(next);
        Assert.Single((await _api.Get($"/api/notifications?limit=2&cursor={Uri.EscapeDataString(next!)}", a.Token)).Ok()["items"].EnumerateArray());

        var first = page["items"][0].GetProperty("id").GetString();
        Assert.Equal("follow", page["items"][0].GetProperty("type").GetString());
        (await _api.Post($"/api/notifications/{first}/read", other.Token)).FailsWith("NTF_NOT_FOUND");
        (await _api.Post($"/api/notifications/{first}/read", a.Token)).Ok();
        Assert.Equal(2, await Unread(a));

        Assert.Equal(2, (await _api.Post("/api/notifications/read-all", a.Token)).Ok()["updated"].GetInt32());
        Assert.Equal(0, await Unread(a));
        (await _api.Get("/api/notifications", (await _api.Staff()).Token)).FailsWith("NTF_ROLE_NOT_ALLOWED");
    }

    /// <summary>BR-MAT-11: người bị chặn không nhận thông báo từ người kia.</summary>
    [Fact]
    public async Task BR_MAT_11_blocked_user_gets_no_notifications()
    {
        var a = await _api.Member("ntf-blk-a");
        var b = await _api.Member("ntf-blk-b");
        (await _api.Put($"/api/blocks/{b.Id}", a.Token)).Ok();
        var place = await _api.Place(a, "Quán ntf-blk");

        var post = await _api.Post("/api/posts", a.Token, new { postType = "recommend", placeId = place, content = "x", mentions = new { userIds = new[] { b.Id } } });

        // BR-SOC-05: chỉ nhắc được người mình thấy; người đã chặn nhau thì không nhắc được, nên cũng không có thông báo.
        post.Fails(400, "SOC_INVALID_MENTION");
        Assert.Equal(0, await ApiClient.Count("select count(*) from notifications where recipient_id = @b and actor_id = @a", ("b", b.Id), ("a", a.Id)));
    }

    /// <summary>
    /// BR-SOC-05: nhắc tên người và quán trong bài, người được nhắc và chủ quán nhận thông báo. BR-SOC-06: sửa bài chỉ báo người mới
    /// được nhắc.
    /// </summary>
    [Fact]
    public async Task BR_SOC_05_BR_SOC_06_mentions_notify_and_edit_notifies_only_new_people()
    {
        var author = await _api.Member("ntf-men-a");
        var b = await _api.Member("ntf-men-b");
        var c = await _api.Member("ntf-men-c");
        var (owner, shopId, place) = await _api.Shop("ntf-men-s");

        var post = (await _api.Post("/api/posts", author.Token, new
        {
            postType = "recommend", placeId = place, content = "Đi với @b ở @quán",
            mentions = new { userIds = new[] { b.Id }, shopIds = new[] { shopId } },
        })).Ok().Id;
        Assert.Equal((1, 1), (await Count(b, "mention"), await Count(owner, "mention")));

        (await _api.Patch($"/api/posts/{post}", author.Token, new
        {
            content = "Đi với @b, @c ở @quán", mentions = new { userIds = new[] { b.Id, c.Id }, shopIds = new[] { shopId } },
        })).Ok();

        Assert.Equal((1, 1, 1), (await Count(b, "mention"), await Count(c, "mention"), await Count(owner, "mention")));

        var comment = (await _api.Post($"/api/posts/{post}/comments", author.Token, new { content = "@c", mentions = new { userIds = new[] { c.Id } } })).Ok().Id;
        Assert.Equal(2, await Count(c, "mention"));
        (await _api.Patch($"/api/comments/{comment}", author.Token, new { content = "@c sửa", mentions = new { userIds = new[] { c.Id } } })).Ok();
        Assert.Equal(2, await Count(c, "mention"));
    }

    /// <summary>
    /// BR-SOC-09: người được nhắc tự gỡ nhắc tên của mình, bài vẫn giữ. BR-SOC-08: bài đã xóa không còn trong trang "được nhắc tới".
    /// </summary>
    [Fact]
    public async Task BR_SOC_09_BR_SOC_08_remove_own_mention_and_deleted_posts_leave_mentions_page()
    {
        var author = await _api.Member("ntf-rm-a");
        var b = await _api.Member("ntf-rm-b");
        var place = await _api.Place(author, "Quán ntf-rm");
        var kept = (await _api.Post("/api/posts", author.Token, new { postType = "recommend", placeId = place, content = "@b", mentions = new { userIds = new[] { b.Id } } })).Ok().Id;
        var deleted = (await _api.Post("/api/posts", author.Token, new { postType = "recommend", placeId = place, content = "@b nữa", mentions = new { userIds = new[] { b.Id } } })).Ok().Id;

        var mine = (await _api.Get("/api/me/mentions", b.Token)).Ok()["items"].EnumerateArray().ToList();
        Assert.Equal(2, mine.Count);

        Assert.Equal(204, (await _api.Delete($"/api/posts/{deleted}", author.Token)).Status);
        var after = (await _api.Get("/api/me/mentions", b.Token)).Ok()["items"].EnumerateArray().ToList();
        Assert.Equal([kept], after.Select(m => m.GetProperty("postId").GetString()));

        var mentionId = after[0].GetProperty("mentionId").GetString();
        (await _api.Delete($"/api/mentions/{mentionId}", author.Token)).FailsWith("SOC_MENTION_NOT_FOUND");
        Assert.Equal(204, (await _api.Delete($"/api/mentions/{mentionId}", b.Token)).Status);
        Assert.Empty((await _api.Get("/api/me/mentions", b.Token)).Ok()["items"].EnumerateArray());
        (await _api.Get($"/api/posts/{kept}", b.Token)).Ok();
    }

    /// <summary>BR-BKG-13: mỗi lần đổi trạng thái đơn, bên còn lại nhận booking_update (đơn mới cho Shop; xác nhận, hủy cho khách và Shop).</summary>
    [Fact]
    public async Task BR_BKG_13_each_booking_status_change_notifies_the_other_party()
    {
        var m = await _api.Member("ntf-bkg");
        var (owner, shopId, _) = await _api.Shop("ntf-bkg-s");

        var id = (await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(3)), partySize = 2 })).Ok().Id;
        Assert.Equal((0, 1), (await Count(m, "booking_update"), await Count(owner, "booking_update")));

        (await _api.Post($"/api/shop/bookings/{id}/confirm", owner.Token)).Ok();
        Assert.Equal((1, 1), (await Count(m, "booking_update"), await Count(owner, "booking_update")));

        (await _api.Post($"/api/bookings/{id}/cancel", m.Token, new { reason = "Bận" })).Ok();
        Assert.Equal((1, 2), (await Count(m, "booking_update"), await Count(owner, "booking_update")));

        var second = (await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(4)), partySize = 2 })).Ok().Id;
        (await _api.Post($"/api/shop/bookings/{second}/reject", owner.Token, new { reason = "Hết chỗ" })).Ok();
        Assert.Equal(2, await Count(m, "booking_update"));
    }
}
