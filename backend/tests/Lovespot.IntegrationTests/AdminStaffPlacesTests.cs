using System.Text.Json;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// Web quản trị, mục của Staff: duyệt địa điểm đề xuất (UC-PLC-05) và sửa, ẩn, hiện địa điểm (BR-PLC-15, BR-PLC-16).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdminStaffPlacesTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<int> Notifications(Guid recipient, string type) => ApiClient.Count(
        "select count(*) from notifications where recipient_id = @u and type = @t", ("u", recipient), ("t", type));

    private static Task<int> Category() => ApiFixture.ScalarAsync<int>("select id from categories order by id limit 1");

    /// <summary>Hàng đợi đề xuất xếp cũ trước: duyệt hết các trang để tìm đề xuất của test.</summary>
    private async Task<JsonElement?> FindProposal(Who staff, string id)
    {
        for (var page = 1; ; page++)
        {
            var res = (await _api.Get($"/api/admin/place-proposals?page={page}&pageSize=50", staff.Token)).Ok();
            foreach (var item in res["items"].EnumerateArray())
            {
                if (item.GetProperty("id").GetString() == id)
                {
                    return item;
                }
            }

            if (!res["hasMore"].GetBoolean())
            {
                return null;
            }
        }
    }

    /// <summary>
    /// UC-PLC-05, BR-PLC-02, BR-PLC-10: Staff thấy hàng đợi đề xuất kèm người đề xuất; xem đủ thông tin quán chờ duyệt; từ chối
    /// bắt buộc lý do, người đề xuất nhận thông báo và thấy lý do; duyệt thì quán hiện cho mọi người. Member không vào được hàng đợi.
    /// </summary>
    [Fact]
    public async Task UC_PLC_05_staff_reviews_proposals_with_reason_and_proposer_is_notified()
    {
        var staff = await _api.Staff();
        var member = await _api.Member("adm-prop");
        var category = await Category();
        var rejected = (await _api.Post("/api/place-proposals", member.Token, new
        {
            name = $"Quán {ApiClient.Run("prop-r")}", address = "12 Lê Lợi", lat = 10.77, lng = 106.70, categoryId = category,
            phone = "0281234567", priceMin = 30000, priceMax = 80000,
        })).Ok().Id;
        var approved = (await _api.Post("/api/place-proposals", member.Token, new
        {
            name = $"Quán {ApiClient.Run("prop-a")}", address = "1 Nguyễn Huệ", lat = 10.78, lng = 106.70, categoryId = category,
        })).Ok().Id;

        (await _api.Get("/api/admin/place-proposals", member.Token)).Fails(403);
        var queued = await FindProposal(staff, rejected);
        Assert.NotNull(queued);
        Assert.Equal("user", queued!.Value.GetProperty("source").GetString());
        Assert.Equal(member.Id.ToString(), queued.Value.GetProperty("createdBy").GetString());
        Assert.Equal($"T adm-prop", queued.Value.GetProperty("proposerName").GetString());

        // Staff xem đủ thông tin quán chờ duyệt trước khi quyết định.
        var detail = (await _api.Get($"/api/admin/places/{rejected}", staff.Token)).Ok();
        Assert.Equal("pending", detail["status"].GetString());
        Assert.Equal("0281234567", detail["phone"].GetString());
        Assert.Equal(30000, detail["priceMin"].GetInt32());

        (await _api.Post($"/api/admin/place-proposals/{rejected}/reject", staff.Token, new { reason = " " })).Fails(400, "VALIDATION_FAILED");
        var before = await Notifications(member.Id, "place_review_result");
        (await _api.Post($"/api/admin/place-proposals/{rejected}/reject", staff.Token, new { reason = "Trùng với quán đã có" })).Ok();
        Assert.Equal(before + 1, await Notifications(member.Id, "place_review_result"));
        var mine = (await _api.Get("/api/me/place-proposals", member.Token)).Ok()["items"].EnumerateArray()
            .Single(p => p.GetProperty("id").GetString() == rejected);
        Assert.Equal("rejected", mine.GetProperty("status").GetString());
        Assert.Equal("Trùng với quán đã có", mine.GetProperty("rejectReason").GetString());
        Assert.Null(await FindProposal(staff, rejected));
        (await _api.Post($"/api/admin/place-proposals/{rejected}/approve", staff.Token)).FailsWith("PLC_PROPOSAL_NOT_PENDING");

        (await _api.Post($"/api/admin/place-proposals/{approved}/approve", staff.Token)).Ok();
        Assert.Equal(before + 2, await Notifications(member.Id, "place_review_result"));
        (await _api.Get($"/api/places/{approved}")).Ok();
    }

    /// <summary>
    /// BR-PLC-15: Staff sửa mọi thông tin địa điểm; Member, Shop không dùng được API này. BR-PLC-16: ẩn bắt buộc lý do, Shop của
    /// quán nhận thông báo kèm lý do, quán biến mất khỏi trang người dùng; hiện lại thì xem được như cũ. Lần sửa được ghi nhật ký.
    /// </summary>
    [Fact]
    public async Task BR_PLC_15_BR_PLC_16_staff_edits_hides_with_reason_and_shows_again()
    {
        var staff = await _api.Staff();
        var (owner, _, place) = await _api.Shop("adm-edit");
        var tag = await ApiFixture.ScalarAsync<int>("select id from tags order by id limit 1");

        (await _api.Patch($"/api/admin/places/{place}", owner.Token, new { name = "Shop tự đổi tên" })).Fails(403);
        var newName = $"Quán {ApiClient.Run("edited")}";
        var edited = (await _api.Patch($"/api/admin/places/{place}", staff.Token, new
        {
            name = newName, address = "99 Đồng Khởi", phone = "0909000111", priceMin = 50000, priceMax = 120000,
            openHours = new Dictionary<string, string> { ["mon-sun"] = "08:00-22:00" }, tagIds = new[] { tag },
        })).Ok();
        Assert.Equal(newName, edited["name"].GetString());
        Assert.Equal("99 Đồng Khởi", edited["address"].GetString());
        Assert.Equal("08:00-22:00", edited["openHours"].GetProperty("mon-sun").GetString());
        Assert.Single(edited["tags"].EnumerateArray());
        Assert.True(await ApiClient.Count(
            "select count(*) from audit_logs where table_name = 'places' and record_id = @p and action = 'update' and actor_id = @s and new_data->>'name' = @n",
            ("p", place.ToString()), ("s", staff.Id), ("n", newName)) >= 1);

        (await _api.Patch($"/api/admin/places/{place}", staff.Token, new { status = "hidden" })).Fails(400, "VALIDATION_FAILED");
        (await _api.Patch($"/api/admin/places/{place}", staff.Token, new { status = "pending" })).Fails(400, "VALIDATION_FAILED");
        var before = await Notifications(owner.Id, "place_hidden");
        var hidden = (await _api.Patch($"/api/admin/places/{place}", staff.Token, new { status = "hidden", hiddenReason = "Sai giờ mở cửa" })).Ok();
        Assert.Equal("hidden", hidden["status"].GetString());
        Assert.Equal("Sai giờ mở cửa", hidden["statusReason"].GetString());
        Assert.Equal(before + 1, await Notifications(owner.Id, "place_hidden"));
        Assert.Equal("Sai giờ mở cửa", (await _api.Get("/api/shop", owner.Token)).Ok()["placeHiddenReason"].GetString());
        (await _api.Get($"/api/places/{place}")).FailsWith("PLC_NOT_FOUND");
        var hiddenList = (await _api.Get($"/api/admin/places?status=hidden&q={Uri.EscapeDataString(newName)}", staff.Token)).Ok();
        Assert.Single(hiddenList["items"].EnumerateArray());

        (await _api.Patch($"/api/admin/places/{place}", staff.Token, new { status = "active" })).Ok();
        Assert.Equal(newName, (await _api.Get($"/api/places/{place}")).Ok()["name"].GetString());
    }
}
