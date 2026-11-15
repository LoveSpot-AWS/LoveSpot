using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Plan (UC-AI-03): plan chung của Couple, chia sẻ lên tường, chặng và đơn đặt chỗ.</summary>
[Collection(ApiCollection.Name)]
public sealed class PlanTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private async Task<Res> NewPlan(Who who, Guid placeId, bool forCouple = false, string title = "Hẹn hò") =>
        (await _api.Post("/api/plans", who.Token, new { title, forCouple, items = new[] { new { placeId } } })).Ok();

    private static string ItemId(Res plan, int index = 0) => plan["items"][index].GetProperty("id").GetString()!;

    private static bool HasPlan(Res page, string id) => page["items"].EnumerateArray().Any(p => p.GetProperty("id").GetString() == id);

    // ---------- Plan chung của Couple ----------

    /// <summary>
    /// BR-AI-17: plan chung do hai người cùng xem, cùng sửa; người ngoài không thấy; plan cá nhân chỉ người tạo thấy. Couple kết
    /// thúc thì cả hai chỉ còn xem (BR-MAT-15).
    /// </summary>
    [Fact]
    public async Task BR_AI_17_couple_plan_shared_editing_then_read_only_after_couple_ends()
    {
        var (a, b, coupleId) = await _api.Couple("plan17");
        var outsider = await _api.Member("plan17-o");
        var p1 = await _api.Place(a, "Quán plan17 một");
        var p2 = await _api.Place(a, "Quán plan17 hai");
        var plan = await NewPlan(a, p1, forCouple: true);
        var id = plan.Id;
        Assert.Equal(coupleId.ToString(), plan["coupleId"].GetString());
        var personal = (await NewPlan(a, p1, title: "Riêng")).Id;

        var added = (await _api.Post($"/api/plans/{id}/items", b.Token, new { placeId = p2, note = "B thêm" })).Ok();
        Assert.Equal(2, added["items"].GetArrayLength());
        var order = added["items"].EnumerateArray().Select(i => i.GetProperty("id").GetString()).Reverse().ToArray();
        (await _api.Put($"/api/plans/{id}/items/order", a.Token, new { itemIds = order })).Ok();
        (await _api.Patch($"/api/plans/{id}", b.Token, new { title = "Đổi tên" })).Ok();
        Assert.True((await _api.Get($"/api/plans/{id}", b.Token)).Ok()["canEdit"].GetBoolean());
        Assert.True(HasPlan((await _api.Get("/api/plans?scope=couple", b.Token)).Ok(), id));

        (await _api.Get($"/api/plans/{id}", outsider.Token)).FailsWith("AI_PLAN_NOT_FOUND");
        (await _api.Get($"/api/plans/{personal}", b.Token)).FailsWith("AI_PLAN_NOT_FOUND");

        (await _api.Post("/api/couple/end", a.Token)).Ok();

        foreach (var who in new[] { a, b })
        {
            var view = (await _api.Get($"/api/plans/{id}", who.Token)).Ok();
            Assert.False(view["canEdit"].GetBoolean());
            Assert.Equal("Đổi tên", view["title"].GetString());
            (await _api.Patch($"/api/plans/{id}", who.Token, new { title = "Sửa nữa" })).FailsWith("AI_PLAN_READ_ONLY");
            (await _api.Post($"/api/plans/{id}/items", who.Token, new { placeId = p1 })).FailsWith("AI_PLAN_READ_ONLY");
        }
    }

    /// <summary>BR-AI-17: không có Couple thì không tạo plan chung được.</summary>
    [Fact]
    public async Task BR_AI_17_couple_plan_requires_active_couple()
    {
        var m = await _api.Member("plan17-solo");
        var place = await _api.Place(m, "Quán plan17 solo");
        var r = await _api.Post("/api/plans", m.Token, new { title = "x", forCouple = true, items = new[] { new { placeId = place } } });
        r.Fails(409, "AI_NO_COUPLE");
    }

    // ---------- Chia sẻ ----------

    /// <summary>
    /// BR-AI-16: chỉ người tạo bật chia sẻ; plan hiện ở trang cá nhân người tạo cho người đã đăng nhập, chỉ đọc; không hiện với người
    /// đã chặn nhau; không lên bảng tin; tắt chia sẻ thì ẩn.
    /// </summary>
    [Fact]
    public async Task BR_AI_16_shared_plan_on_profile_read_only_hidden_from_blocked_not_in_feed()
    {
        var (a, b, _) = await _api.Couple("plan16");
        var viewer = await _api.Member("plan16-v");
        var blocked = await _api.Member("plan16-b");
        var place = await _api.Place(a, "Quán plan16");
        var id = (await NewPlan(a, place, forCouple: true)).Id;

        (await _api.Patch($"/api/plans/{id}", b.Token, new { isShared = true })).Fails(403, "AI_SHARE_CREATOR_ONLY");
        Assert.True((await _api.Patch($"/api/plans/{id}", a.Token, new { isShared = true })).Ok()["isShared"].GetBoolean());
        (await _api.Put($"/api/blocks/{blocked.Id}", a.Token)).Ok();

        Assert.True(HasPlan((await _api.Get($"/api/users/{a.Id}/plans", viewer.Token)).Ok(), id));
        var view = (await _api.Get($"/api/plans/{id}", viewer.Token)).Ok();
        Assert.False(view["canEdit"].GetBoolean());
        (await _api.Patch($"/api/plans/{id}", viewer.Token, new { title = "Chiếm" })).Fails(404, "AI_PLAN_NOT_FOUND");
        Assert.Equal(401, (await _api.Get($"/api/users/{a.Id}/plans")).Status);

        var hidden = await _api.Get($"/api/users/{a.Id}/plans", blocked.Token);
        Assert.False(HasPlan(hidden.Ok(), id));
        (await _api.Get($"/api/plans/{id}", blocked.Token)).FailsWith("AI_PLAN_NOT_FOUND");
        Assert.DoesNotContain(id, (await _api.Get("/api/feed", viewer.Token)).Ok().Body.ToString());

        (await _api.Patch($"/api/plans/{id}", a.Token, new { isShared = false })).Ok();
        Assert.False(HasPlan((await _api.Get($"/api/users/{a.Id}/plans", viewer.Token)).Ok(), id));
        (await _api.Get($"/api/plans/{id}", viewer.Token)).FailsWith("AI_PLAN_NOT_FOUND");
    }

    // ---------- Chặng và đơn đặt chỗ ----------

    /// <summary>
    /// BR-BKG-10: đơn gắn chặng hiện trên plan; địa điểm chặng phải trùng quán; chặng đang có đơn thì không đổi địa điểm, không xóa;
    /// đơn bị hủy hoặc bị từ chối thì chặng đặt lại được.
    /// </summary>
    [Fact]
    public async Task BR_BKG_10_plan_item_booking_rules()
    {
        var m = await _api.Member("plan-bkg");
        var (owner, shopId, shopPlace) = await _api.Shop("plan-bkg-s");
        var otherPlace = await _api.Place(m, "Quán plan-bkg khác");
        var plan = (await _api.Post("/api/plans", m.Token, new { title = "x", items = new[] { new { placeId = shopPlace }, new { placeId = otherPlace } } })).Ok();
        var id = plan.Id;
        var item = ItemId(plan);
        var mismatch = ItemId(plan, 1);

        (await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(3)), partySize = 2, planItemId = mismatch }))
            .FailsWith("BKG_PLACE_MISMATCH");

        var first = (await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(3)), partySize = 2, planItemId = item })).Ok().Id;
        var booking = (await _api.Get($"/api/plans/{id}", m.Token)).Ok()["items"][0].GetProperty("booking");
        Assert.Equal((first, "pending"), (booking.GetProperty("id").GetString(), booking.GetProperty("status").GetString()));

        (await _api.Patch($"/api/plans/{id}/items/{item}", m.Token, new { placeId = otherPlace })).FailsWith("AI_ITEM_HAS_BOOKING");
        (await _api.Patch($"/api/plans/{id}/items/{item}", m.Token, new { note = "Đến sớm" })).Ok();
        (await _api.Delete($"/api/plans/{id}/items/{item}", m.Token)).FailsWith("AI_ITEM_HAS_BOOKING");

        (await _api.Post($"/api/bookings/{first}/cancel", m.Token, new { reason = "Đổi giờ" })).Ok();
        var second = (await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(4)), partySize = 2, planItemId = item })).Ok().Id;
        (await _api.Post($"/api/shop/bookings/{second}/reject", owner.Token, new { reason = "Hết chỗ" })).Ok();
        (await _api.Post("/api/bookings", m.Token, new { shopId, bookingTime = ApiClient.At(TimeSpan.FromHours(5)), partySize = 2, planItemId = item })).Ok();

        // Chặng đã từng có đơn (mọi trạng thái) thì plan không xóa được.
        (await _api.Delete($"/api/plans/{id}", m.Token)).Fails(409, "AI_ITEM_HAS_BOOKING");
    }

    /// <summary>Plan có từ 1 đến 10 chặng; đổi thứ tự phải gồm đúng các chặng; xóa chặng đánh số lại; plan chưa có đơn thì xóa được.</summary>
    [Fact]
    public async Task Plan_item_limits_reorder_and_delete()
    {
        var m = await _api.Member("plan-lim");
        var place = await _api.Place(m, "Quán plan-lim");
        var plan = await NewPlan(m, place);
        var id = plan.Id;
        var only = ItemId(plan);

        (await _api.Delete($"/api/plans/{id}/items/{only}", m.Token)).FailsWith("AI_PLAN_NEEDS_ITEM");
        Res last = plan;
        for (var i = 1; i < 10; i++)
        {
            last = (await _api.Post($"/api/plans/{id}/items", m.Token, new { placeId = place })).Ok();
        }

        Assert.Equal(10, last["items"].GetArrayLength());
        (await _api.Post($"/api/plans/{id}/items", m.Token, new { placeId = place })).FailsWith("AI_PLAN_TOO_MANY_ITEMS");
        (await _api.Put($"/api/plans/{id}/items/order", m.Token, new { itemIds = new[] { only } })).FailsWith("AI_INVALID_ORDER");

        var afterDelete = (await _api.Delete($"/api/plans/{id}/items/{ItemId(last, 4)}", m.Token)).Ok();
        Assert.Equal(Enumerable.Range(1, 9), afterDelete["items"].EnumerateArray().Select(i => i.GetProperty("sortOrder").GetInt32()));
        Assert.Equal(204, (await _api.Delete($"/api/plans/{id}", m.Token)).Status);
        (await _api.Get($"/api/plans/{id}", m.Token)).FailsWith("AI_PLAN_NOT_FOUND");
    }

    /// <summary>BR-AI-06, BR-AI-19: plan từ bản nháp AI ghi generated_by_ai; bản nháp của Guest không lưu được.</summary>
    [Fact]
    public async Task BR_AI_06_plan_from_ai_draft_is_marked_and_guest_draft_cannot_be_saved()
    {
        var m = await _api.Member("plan06");
        await _api.Place(m, "Quán plan06 một");
        await _api.Place(m, "Quán plan06 hai");
        var area = new { minLat = 10.69, maxLat = 10.71, minLng = 106.69, maxLng = 106.71 };
        var body = new { area, planDate = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd"), stops = 2 };
        var draft = (await _api.Post("/api/ai/plans", m.Token, body)).Ok();
        var items = draft["items"].EnumerateArray().Select(i => new { placeId = i.GetProperty("place").GetProperty("id").GetGuid() }).ToArray();

        var saved = (await _api.Post("/api/plans", m.Token, new { title = draft["title"].GetString(), aiRequestId = draft["requestId"].GetGuid(), items })).Ok();
        Assert.True(saved["generatedByAi"].GetBoolean());

        var guestDraft = (await new ApiClient(fixture) { ClientIp = "198.51.100.66" }.Post("/api/ai/plans", body: body)).Ok();
        (await _api.Post("/api/plans", m.Token, new { title = "x", aiRequestId = guestDraft["requestId"].GetGuid(), items })).FailsWith("AI_INVALID_REQUEST");
    }
}
