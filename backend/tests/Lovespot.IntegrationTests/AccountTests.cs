using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Tài khoản (UC-ACC): Guest, hồ sơ, tự khóa, rút đồng ý chính sách, tài khoản Shop.</summary>
[Collection(ApiCollection.Name)]
public sealed class AccountTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<string?> Status(Who who) =>
        ApiFixture.ScalarAsync<string>("select status from users where id = @u", ("u", who.Id));

    /// <summary>BR-ACC-01: Guest xem địa điểm, bản đồ, bài đăng; ghép đôi, đặt chỗ, đăng bài phải đăng nhập.</summary>
    [Fact]
    public async Task BR_ACC_01_guest_reads_places_and_feed_but_cannot_act()
    {
        var m = await _api.Member("acc01");
        var place = await _api.Place(m, "Quán acc01");

        (await _api.Get("/api/places")).Ok();
        (await _api.Get($"/api/places/{place}")).Ok();
        (await _api.Get("/api/feed")).Ok();

        Assert.Equal(401, (await _api.Post("/api/matching/swipes", body: new { toUserId = m.Id, action = "like" })).Status);
        Assert.Equal(401, (await _api.Post("/api/posts", body: new { postType = "recommend", placeId = place, content = "x" })).Status);
        Assert.Equal(401, (await _api.Post("/api/bookings", body: new { shopId = Guid.NewGuid(), bookingTime = ApiClient.At(TimeSpan.FromHours(2)), partySize = 2 })).Status);
    }

    /// <summary>BR-ACC-14: Member phải đủ 18 tuổi theo ngày sinh tự khai.</summary>
    [Fact]
    public async Task BR_ACC_14_underage_member_cannot_complete_profile()
    {
        var ex = await Record.ExceptionAsync(() => _api.Member("acc14", birthDate: DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-17)));
        Assert.NotNull(ex);
        Assert.Contains("ACC_UNDERAGE", ex.Message);
    }

    /// <summary>BR-ACC-16, BR-ACC-10: sửa họ tên không giới hạn số lần, mỗi lần một dòng nhật ký; nhật ký không có mật khẩu.</summary>
    [Fact]
    public async Task BR_ACC_16_BR_ACC_10_name_changes_unlimited_and_each_logged()
    {
        var m = await _api.Member("acc16");
        var before = await ApiClient.Count(
            "select count(*) from audit_logs where table_name = 'users' and record_id = @r", ("r", m.Id.ToString()));

        foreach (var name in new[] { "Tên một", "Tên hai", "Tên ba" })
        {
            (await _api.Patch("/api/me/profile", m.Token, new { fullName = name })).Ok();
        }

        Assert.Equal("Tên ba", (await _api.Get("/api/me", m.Token)).Ok()["fullName"].GetString());
        Assert.Equal(before + 3, await ApiClient.Count(
            "select count(*) from audit_logs where table_name = 'users' and record_id = @r", ("r", m.Id.ToString())));
        Assert.Equal(0, await ApiClient.Count(
            "select count(*) from audit_logs where table_name = 'users' and record_id = @r and (coalesce(old_data::text, '') || new_data::text) ilike '%password%'",
            ("r", m.Id.ToString())));
    }

    /// <summary>
    /// BR-ACC-07, BR-ACC-08: tự khóa thì hồ sơ ẩn với người khác, tài khoản chỉ đăng nhập lại để mở; người còn lại trong Couple vẫn
    /// thấy Couple (BR-MAT-16). Đăng nhập lại thì mở và hồ sơ hiện lại.
    /// </summary>
    [Fact]
    public async Task BR_ACC_07_BR_ACC_08_deactivated_profile_hidden_until_sign_in()
    {
        var (a, partner, _) = await _api.Couple("acc07");
        var viewer = await _api.Member("acc07-v");

        (await _api.Post("/api/me/deactivate", a.Token, new { cancelUpcomingBookings = false })).Ok();

        Assert.Equal("deactivated", await Status(a));
        (await _api.Get($"/api/users/{a.Id}", viewer.Token)).FailsWith("MAT_USER_NOT_FOUND");
        var couple = (await _api.Get("/api/couple", partner.Token)).Ok();
        Assert.Equal(a.Id.ToString(), couple["partner"].GetProperty("id").GetString());
        Assert.True(couple["partnerDeactivated"].GetBoolean());
        (await _api.Get("/api/matches", a.Token)).Fails(403, "ACC_DEACTIVATED");

        Assert.True((await _api.Post("/api/me/sign-in", a.Token)).Ok()["reactivated"].GetBoolean());
        Assert.Equal("active", await Status(a));
        (await _api.Get($"/api/users/{a.Id}", viewer.Token)).Ok();
        Assert.False((await _api.Get("/api/couple", partner.Token)).Ok()["partnerDeactivated"].GetBoolean());
    }

    /// <summary>BR-ACC-07: Couple chỉ thấy cờ tự khóa; người kia bị khóa có thời hạn thì không lộ (partnerDeactivated = false).</summary>
    [Fact]
    public async Task BR_ACC_07_couple_does_not_reveal_suspension()
    {
        var (a, partner, _) = await _api.Couple("acc07-sus");
        var violation = await ApiFixture.ScalarAsync<int>("select id from violation_types order by id limit 1");
        (await _api.Post($"/api/admin/users/{a.Id}/sanctions", (await _api.Admin()).Token,
            new { violationTypeId = violation, type = "suspend", durationDays = 7, reason = "Quấy rối" })).Ok();

        Assert.Equal("suspended", await Status(a));
        var couple = (await _api.Get("/api/couple", partner.Token)).Ok();
        Assert.False(couple["partnerDeactivated"].GetBoolean());
        Assert.DoesNotContain("suspend", couple.Body.ToString());
    }

    /// <summary>
    /// BR-ACC-17: rút đồng ý thì bị chặn như chưa đồng ý: chỉ còn xem tài khoản, đồng ý lại hoặc xóa; hồ sơ ẩn như tự khóa; đăng nhập
    /// không tự mở. Đồng ý lại thì mở.
    /// </summary>
    [Fact]
    public async Task BR_ACC_17_revoked_consent_blocks_until_consent_again()
    {
        var m = await _api.Member("acc17");
        var viewer = await _api.Member("acc17-v");

        (await _api.Post("/api/me/consents/revoke", m.Token)).Ok();

        Assert.Equal("deactivated", await Status(m));
        (await _api.Get($"/api/users/{m.Id}", viewer.Token)).FailsWith("MAT_USER_NOT_FOUND");
        (await _api.Get("/api/matches", m.Token)).Fails(403, "ACC_CONSENT_REQUIRED");
        (await _api.Get("/api/me", m.Token)).Ok();
        var signIn = (await _api.Post("/api/me/sign-in", m.Token)).Ok();
        Assert.False(signIn["reactivated"].GetBoolean());
        Assert.Equal("deactivated", await Status(m));

        (await _api.Post("/api/me/consents", m.Token, new { policyVersion = "dev-1" })).Ok();
        Assert.Equal("active", await Status(m));
        (await _api.Get("/api/matches", m.Token)).Ok();
        (await _api.Get($"/api/users/{m.Id}", viewer.Token)).Ok();
    }

    /// <summary>BR-ACC-15: tài khoản Shop không khai giới tính, ngày sinh; không có giới tính muốn tìm (BR-ACC-05).</summary>
    [Fact]
    public async Task BR_ACC_15_shop_account_has_no_gender_or_birth_date()
    {
        var (shop, _, _) = await _api.Shop("acc15");
        var me = (await _api.Get("/api/me", shop.Token)).Ok();

        Assert.Equal("shop", me["role"].GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, me["genderId"].ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, me["birthDate"].ValueKind);
        var (g1, _) = await _api.Genders();
        (await _api.Patch("/api/me/profile", shop.Token, new { seekingGenderIds = new[] { g1 } })).FailsWith("ACC_SHOP_NO_MATCHING");
    }
}
