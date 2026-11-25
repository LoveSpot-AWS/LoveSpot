using System.Text.Json;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>
/// Web quản trị, màn Duyệt Shop (UC-PLC-07) và Gói, tham số (UC-AI-06, BR-ADM-12, BR-ADM-15): chỉ Admin; dữ liệu màn hình cần.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdminShopParamsTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private async Task<Who> ShopAccount(string name)
    {
        var sub = ApiClient.Run(name);
        var email = $"{sub}@test.lovespot";
        var token = await _api.Token(sub, email);
        var account = (await _api.Post("/api/shop/account", token, new { fullName = $"T chủ {name}", policyVersion = "dev-1" })).Ok();
        return new Who(token, Guid.Parse(account["userId"].GetString()!), sub, email);
    }

    private static Task<int> ShopResults(Who owner) => ApiClient.Count(
        "select count(*) from notifications where recipient_id = @u and type = 'shop_review_result'", ("u", owner.Id));

    /// <summary>Hàng đợi Shop chờ duyệt xếp cũ trước: duyệt hết các trang để tìm đơn của test.</summary>
    private async Task<JsonElement> FindShop(Who admin, string status, string shopId)
    {
        for (var page = 1; ; page++)
        {
            var res = (await _api.Get($"/api/admin/shops?status={status}&page={page}&pageSize=50", admin.Token)).Ok();
            foreach (var item in res["items"].EnumerateArray())
            {
                if (item.GetProperty("id").GetString() == shopId)
                {
                    return item;
                }
            }

            Assert.True(res["hasMore"].GetBoolean(), $"Không thấy đơn Shop {shopId} ở trạng thái {status}.");
        }
    }

    /// <summary>
    /// UC-PLC-07, BR-PLC-03, BR-PLC-12, BR-PLC-10: chỉ Admin xem hàng đợi và duyệt; hồ sơ có tên doanh nghiệp, giấy phép, địa điểm,
    /// người đại diện; từ chối bắt buộc lý do, Shop nhận thông báo và thấy lý do; nộp lại rồi được duyệt thì nhận thông báo lần nữa;
    /// đã xử lý thì không duyệt lại được.
    /// </summary>
    [Fact]
    public async Task UC_PLC_07_admin_reviews_shop_with_reason_and_owner_is_notified()
    {
        var admin = await _api.Admin();
        var staff = await _api.Staff();
        var owner = await ShopAccount("adm-shop");
        var place = await _api.Place(owner, $"Quán {ApiClient.Run("adm-shop")}");
        var shopId = (await _api.Post("/api/shop/registration", owner.Token,
            new { placeId = place, businessName = "Công ty Quán Thử", licenseNo = "GP-0123" })).Ok().Id;

        (await _api.Get("/api/admin/shops", staff.Token)).Fails(403);
        (await _api.Post($"/api/admin/shops/{shopId}/approve", staff.Token)).Fails(403);

        var pending = await FindShop(admin, "pending", shopId);
        Assert.Equal("Công ty Quán Thử", pending.GetProperty("businessName").GetString());
        Assert.Equal("GP-0123", pending.GetProperty("licenseNo").GetString());
        Assert.Equal(place.ToString(), pending.GetProperty("placeId").GetString());
        Assert.Equal(owner.Id.ToString(), pending.GetProperty("ownerUserId").GetString());
        Assert.Equal(owner.Email, pending.GetProperty("ownerEmail").GetString());

        (await _api.Post($"/api/admin/shops/{shopId}/reject", admin.Token, new { reason = "  " })).Fails(400, "VALIDATION_FAILED");
        var before = await ShopResults(owner);
        var rejected = (await _api.Post($"/api/admin/shops/{shopId}/reject", admin.Token, new { reason = "Giấy phép không đọc được" })).Ok();
        Assert.Equal("rejected", rejected["status"].GetString());
        Assert.Equal(before + 1, await ShopResults(owner));
        Assert.Equal("Giấy phép không đọc được", (await _api.Get("/api/shop", owner.Token)).Ok()["rejectReason"].GetString());
        (await _api.Post($"/api/admin/shops/{shopId}/approve", admin.Token)).Fails(409);

        // BR-PLC-12: nộp lại trên đơn cũ, rồi được duyệt.
        (await _api.Put("/api/shop/registration", owner.Token, new { placeId = place, businessName = "Công ty Quán Thử", licenseNo = "GP-0124" })).Ok();
        var approved = (await _api.Post($"/api/admin/shops/{shopId}/approve", admin.Token)).Ok();
        Assert.Equal("approved", approved["status"].GetString());
        Assert.Equal(before + 2, await ShopResults(owner));
        Assert.Equal("approved", (await FindShop(admin, "approved", shopId)).GetProperty("status").GetString());
        (await _api.Post($"/api/admin/shops/{shopId}/reject", admin.Token, new { reason = "Muộn" })).Fails(409);
    }

    /// <summary>
    /// UC-AI-06, BR-AI-07, BR-ADM-15: chỉ Admin cấu hình gói; tạo, sửa, ngừng bán, bán lại đều bắt buộc lý do, lý do ghi vào
    /// nhật ký; số lượt AI không gửi thì giữ nguyên (BR-AI-10, ô bị ẩn); ngừng bán không xóa gói, bán lại được.
    /// </summary>
    [Fact]
    public async Task UC_AI_06_admin_edits_packages_with_reason_and_never_deletes()
    {
        var admin = await _api.Admin();
        var staff = await _api.Staff();
        var name = $"Gói {ApiClient.Run("pkg")}";

        (await _api.Get("/api/admin/packages", staff.Token)).Fails(403);
        (await _api.Post("/api/admin/packages", staff.Token, new { name, price = 49000, durationDays = 30, aiQuota = 0, reason = "x" })).Fails(403);
        (await _api.Post("/api/admin/packages", admin.Token, new { name, price = 49000, durationDays = 30, aiQuota = 7 }))
            .Fails(400, "VALIDATION_FAILED");
        (await _api.Post("/api/admin/packages", admin.Token, new { name, price = 49000, durationDays = 30, aiQuota = 7, reason = "  " }))
            .Fails(400, "VALIDATION_FAILED");
        Assert.Equal(0, await ApiClient.Count("select count(*) from packages where name = @n", ("n", name)));
        var id = (await _api.Post("/api/admin/packages", admin.Token,
            new { name, price = 49000, durationDays = 30, aiQuota = 7, reason = "Mở gói tháng" })).Ok().Id;
        Assert.Equal(1, await AuditReasons(id, "insert", "Mở gói tháng"));

        (await _api.Patch($"/api/admin/packages/{id}", staff.Token, new { price = 59000, reason = "x" })).Fails(403);
        (await _api.Patch($"/api/admin/packages/{id}", admin.Token, new { price = 59000 })).Fails(400, "VALIDATION_FAILED");
        (await _api.Patch($"/api/admin/packages/{id}", admin.Token, new { price = 59000, reason = " " })).Fails(400, "VALIDATION_FAILED");
        var edited = (await _api.Patch($"/api/admin/packages/{id}", admin.Token, new { price = 59000, reason = "Điều chỉnh giá theo khảo sát" })).Ok();
        Assert.Equal(59000, edited["price"].GetInt32());
        Assert.Equal(7, edited["aiQuota"].GetInt32());
        Assert.Equal(1, await ApiClient.Count(
            """
            select count(*) from audit_logs
            where table_name = 'packages' and record_id = @id and action = 'update' and actor_id = @admin
              and reason = 'Điều chỉnh giá theo khảo sát' and (new_data->>'price')::int = 59000
            """,
            ("id", id), ("admin", admin.Id)));

        // Ngừng bán, bán lại: thiếu lý do thì 400 và gói không đổi.
        (await _api.Post($"/api/admin/packages/{id}/deactivate", staff.Token, new { reason = "x" })).Fails(403);
        (await _api.Post($"/api/admin/packages/{id}/deactivate", admin.Token, new { })).Fails(400, "VALIDATION_FAILED");
        (await _api.Post($"/api/admin/packages/{id}/deactivate", admin.Token, new { reason = " " })).Fails(400, "VALIDATION_FAILED");
        Assert.True(await IsActive(id));
        (await _api.Post($"/api/admin/packages/{id}/deactivate", admin.Token, new { reason = "Tạm dừng bán để khảo sát" })).Ok();
        var listed = (await _api.Get("/api/admin/packages", admin.Token)).Ok().Body.EnumerateArray()
            .Single(p => p.GetProperty("id").GetInt32().ToString() == id);
        Assert.False(listed.GetProperty("isActive").GetBoolean());
        Assert.Equal(1, await AuditReasons(id, "update", "Tạm dừng bán để khảo sát"));

        (await _api.Post($"/api/admin/packages/{id}/activate", admin.Token, new { })).Fails(400, "VALIDATION_FAILED");
        Assert.False(await IsActive(id));
        (await _api.Post($"/api/admin/packages/{id}/activate", admin.Token, new { reason = "Bán lại sau khảo sát" })).Ok();
        Assert.True(await IsActive(id));
        Assert.Equal(1, await AuditReasons(id, "update", "Bán lại sau khảo sát"));
        Assert.Equal(1, await ApiClient.Count("select count(*) from packages where id = @id", ("id", int.Parse(id))));
    }

    private static Task<int> AuditReasons(string packageId, string action, string reason) => ApiClient.Count(
        "select count(*) from audit_logs where table_name = 'packages' and record_id = @id and action = @a and reason = @r",
        ("id", packageId), ("a", action), ("r", reason));

    private static async Task<bool> IsActive(string packageId) =>
        await ApiFixture.ScalarAsync<bool>("select is_active from packages where id = @id", ("id", int.Parse(packageId)));

    /// <summary>
    /// BR-ADM-12, BR-ADM-15: danh sách tham số có ai.rate_limit_per_minute và moderation.violation_window_months, cho biết chỉnh
    /// được không, miền giá trị, và lần sửa gần nhất (người sửa, lúc nào, lý do). Staff không xem được.
    /// </summary>
    [Fact]
    public async Task BR_ADM_12_settings_list_shows_constraint_and_last_change()
    {
        var admin = await _api.Admin();
        (await _api.Get("/api/admin/settings", (await _api.Staff()).Token)).Fails(403);

        JsonElement Find(Res res, string key) => res.Body.EnumerateArray().Single(s => s.GetProperty("key").GetString() == key);
        var list = (await _api.Get("/api/admin/settings", admin.Token)).Ok();
        var rate = Find(list, "ai.rate_limit_per_minute");
        Assert.True(rate.GetProperty("editable").GetBoolean());
        Assert.Equal("Số nguyên từ 1 đến 100", rate.GetProperty("constraint").GetString());
        var window = Find(list, "moderation.violation_window_months");
        Assert.True(window.GetProperty("editable").GetBoolean());
        Assert.Equal("Số nguyên từ 1 đến 120", window.GetProperty("constraint").GetString());
        Assert.Equal(12, window.GetProperty("value").GetInt32());

        var key = "moderation.violation_window_months";
        try
        {
            (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 18, reason = "Xem lại 18 tháng" })).Ok();
            var changed = Find((await _api.Get("/api/admin/settings", admin.Token)).Ok(), key);
            Assert.Equal(18, changed.GetProperty("value").GetInt32());
            Assert.Equal(admin.Id.ToString(), changed.GetProperty("updatedBy").GetString());
            Assert.False(string.IsNullOrEmpty(changed.GetProperty("updatedByName").GetString()));
            Assert.Equal("Xem lại 18 tháng", changed.GetProperty("lastReason").GetString());
        }
        finally
        {
            (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 12, reason = "Trả về mặc định" })).Ok();
        }

        Assert.Equal("Trả về mặc định", Find((await _api.Get("/api/admin/settings", admin.Token)).Ok(), key).GetProperty("lastReason").GetString());
    }
}
