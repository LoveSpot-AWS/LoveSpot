using System.Text.Json;
using Lovespot.Business.Accounts;
using Lovespot.Business.Admin;
using Lovespot.Business.Admin.Restore;
using Lovespot.Business.Common;
using Lovespot.Business.Places;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.UnitTests;

public class ConsentPolicyTests
{
    [Theory]
    [InlineData(UserRole.Member, "dev-1", "dev-2", true)]   // đổi phiên bản → phải đồng ý lại
    [InlineData(UserRole.Shop, null, "dev-1", true)]         // chưa có lần đồng ý còn hiệu lực
    [InlineData(UserRole.Member, "dev-2", "dev-2", false)]
    [InlineData(UserRole.Staff, "dev-1", "dev-2", false)]    // Staff, Admin do hệ thống tạo, không qua bước đồng ý
    [InlineData(UserRole.Admin, null, "dev-2", false)]
    public void BR_ADM_15_consent_required_after_policy_change(UserRole role, string? latest, string current, bool required) =>
        Assert.Equal(required, ConsentPolicy.IsRequired(role, latest, current));
}

public class ReactivationPolicyTests
{
    [Theory]
    [InlineData(UserRole.Member, UserStatus.Deactivated, true)]  // BR-ACC-08
    [InlineData(UserRole.Shop, UserStatus.Deactivated, true)]
    [InlineData(UserRole.Staff, UserStatus.Deactivated, false)]  // BR-ADM-13: chỉ Admin mở lại
    [InlineData(UserRole.Member, UserStatus.Suspended, false)]
    public void BR_ADM_13_disabled_staff_not_reactivated_by_sign_in(UserRole role, UserStatus status, bool reactivates) =>
        Assert.Equal(reactivates, ReactivationPolicy.ReactivatesOnSignIn(role, status));
}

public class StaffManagementPolicyTests
{
    private static readonly Guid Admin = Guid.NewGuid();

    [Fact]
    public void BR_ADM_13_admin_manages_staff() =>
        Assert.Null(StaffManagementPolicy.Check(Admin, Guid.NewGuid(), UserRole.Staff));

    [Fact]
    public void BR_ADM_13_cannot_touch_other_admin() =>
        Assert.Equal(StaffManagementPolicy.AdminProtected, StaffManagementPolicy.Check(Admin, Guid.NewGuid(), UserRole.Admin));

    [Fact]
    public void BR_ADM_13_cannot_disable_self() =>
        Assert.Equal(StaffManagementPolicy.AdminProtected, StaffManagementPolicy.Check(Admin, Admin, UserRole.Admin));

    [Fact]
    public void Member_is_not_managed_as_staff() =>
        Assert.Equal(StaffManagementPolicy.NotStaff, StaffManagementPolicy.Check(Admin, Guid.NewGuid(), UserRole.Member));
}

public class SettingRulesTests
{
    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    [Theory]
    [InlineData("social.trash_retention_days", "30", true)]
    [InlineData("social.trash_retention_days", "0", false)]
    [InlineData("social.trash_retention_days", "\"30\"", false)]   // sai kiểu
    [InlineData("bookings.min_lead_minutes", "0", true)]
    [InlineData("moderation.no_show_flag_threshold", "101", false)]
    [InlineData("accounts.policy_version", "\"2026-11\"", true)]
    [InlineData("accounts.policy_version", "\" v2\"", false)]       // khoảng trắng ở đầu
    [InlineData("accounts.policy_version", "\"\"", false)]
    [InlineData("unknown.key", "1", false)]
    public void BR_ADM_12_setting_values_checked(string key, string json, bool valid) =>
        Assert.Equal(valid, SettingRules.Check(key, J(json)) is null);

    [Theory]
    [InlineData(30, 90, true)]
    [InlineData(1440, 1, false)]
    [InlineData(1439, 1, true)]
    public void BR_BKG_17_min_lead_below_max_advance(int minLead, int maxDays, bool valid) =>
        Assert.Equal(valid, SettingRules.CheckBookingWindow(minLead, maxDays) is null);

    [Fact]
    public void BR_AI_03_free_package_must_be_active_user_package_with_zero_price()
    {
        Assert.Null(SettingRules.CheckFreePackage(new Package { Name = "Free", Target = PackageTarget.User, Price = 0 }));
        Assert.NotNull(SettingRules.CheckFreePackage(new Package { Name = "Pro", Target = PackageTarget.User, Price = 99000 }));
        Assert.NotNull(SettingRules.CheckFreePackage(new Package { Name = "Free", Price = 0, IsActive = false }));
        Assert.NotNull(SettingRules.CheckFreePackage(new Package { Name = "Shop", Target = PackageTarget.Shop, Price = 0 }));
        Assert.NotNull(SettingRules.CheckFreePackage(null));
    }
}

public class PlaceVisibilityTests
{
    [Theory]
    [InlineData(PlaceStatus.Active, true)]
    [InlineData(PlaceStatus.Hidden, true)]
    [InlineData(PlaceStatus.Pending, false)]   // đi qua luồng duyệt đề xuất
    [InlineData(PlaceStatus.Rejected, false)]
    public void BR_PLC_15_hide_show_only_approved_places(PlaceStatus status, bool ok) =>
        Assert.Equal(ok, PlaceVisibility.CanToggle(status));

    [Fact]
    public void BR_PLC_15_shop_request_has_no_name_address_or_category() =>
        Assert.Equal(
            ["OpenHours", "Phone", "ImageUrls"],
            typeof(UpdateShopPlaceRequest).GetProperties().Select(p => p.Name).ToArray());
}

public class StatsRangeTests
{
    [Fact]
    public void Default_range_is_last_30_days()
    {
        var (from, to) = StatsRange.Resolve(null, null, new DateOnly(2026, 11, 11));
        Assert.Equal(new DateOnly(2026, 10, 13), from);
        Assert.Equal(new DateOnly(2026, 11, 11), to);
    }

    [Fact]
    public void Missing_days_are_zero()
    {
        var points = StatsRange.Fill(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 3),
            [new DailyRow(new DateOnly(2026, 11, 2), 5)]);
        Assert.Equal([0L, 5L, 0L], points.Select(p => p.Value));
    }

    [Fact]
    public void BR_ADM_14_metrics() =>
        Assert.Equal(
            ["new_users", "new_couples", "new_posts", "bookings", "reports", "revenue", "ai_requests", "ai_success", "ai_fallback"],
            StatsRange.Metrics.Keys);
}

public class RestoreCatalogTests
{
    [Theory]
    [InlineData("posts", "update", true, true)]
    [InlineData("saved_places", "delete", true, true)]
    [InlineData("users", "restore", true, true)]
    [InlineData("posts", "insert", false, false)]           // BR-ADM-16: không hoàn tác thêm mới
    [InlineData("payments", "update", true, false)]         // BR-ADM-07
    [InlineData("subscriptions", "update", true, false)]
    [InlineData("consents", "delete", true, false)]
    [InlineData("couples", "update", true, false)]          // BR-ADM-11
    [InlineData("blocks", "delete", true, false)]           // BR-ADM-16
    [InlineData("user_sanctions", "update", true, false)]
    [InlineData("messages", "update", true, false)]         // BR-ADM-09: không ghi nhật ký
    public void BR_ADM_16_restorable(string table, string action, bool hasOld, bool ok) =>
        Assert.Equal(ok, RestoreCatalog.WhyNotRestorable(table, action, hasOld) is null);

    [Fact]
    public void BR_ADM_07_status_and_role_never_restored()
    {
        Assert.Contains("status", RestoreCatalog.Find("users")!.Excluded);
        Assert.Contains("role", RestoreCatalog.Find("users")!.Excluded);
        Assert.Contains("status", RestoreCatalog.Find("bookings")!.Excluded);
        Assert.Contains("status", RestoreCatalog.Find("shops")!.Excluded);
    }

    [Fact]
    public void Tables_with_excluded_columns_are_not_reinserted()
    {
        Assert.False(RestoreCatalog.Find("users")!.AllowInsert);
        Assert.False(RestoreCatalog.Find("bookings")!.AllowInsert);
        Assert.True(RestoreCatalog.Find("saved_places")!.AllowInsert);
    }

    [Fact]
    public void BR_ADM_16_restorable_table_list() =>
        Assert.Equal(24, RestoreCatalog.TableNames.Count);
}

public class ModifiedLaterTests
{
    private static AuditLogRow Log(string action, string? before, string? after) =>
        new(1, "users", "x", action, before, after, "user", null, null, null, DateTime.UtcNow);

    [Fact]
    public void BR_ADM_06_update_touches_only_changed_columns()
    {
        var log = Log("update", """{"bio":"a","full_name":"N"}""", """{"bio":"b","full_name":"N"}""");
        Assert.True(RestorePlanner.Touches(log, "bio"));
        Assert.False(RestorePlanner.Touches(log, "full_name"));
    }

    [Fact]
    public void BR_ADM_06_insert_and_delete_touch_every_column()
    {
        Assert.True(RestorePlanner.Touches(Log("insert", null, """{"bio":"a"}"""), "full_name"));
        Assert.True(RestorePlanner.Touches(Log("delete", """{"bio":"a"}""", null), "bio"));
    }
}

public class PlaceHiddenTests
{
    [Theory]
    [InlineData(PlaceStatus.Active, PlaceStatus.Hidden, true)]    // BR-PLC-16: ẩn thì báo Shop
    [InlineData(PlaceStatus.Hidden, PlaceStatus.Active, false)]   // hiện lại thì không báo
    [InlineData(PlaceStatus.Hidden, PlaceStatus.Hidden, false)]   // ẩn lại khi đang ẩn: không báo lần nữa
    public void BR_PLC_16_notify_shop_only_when_hiding(PlaceStatus current, PlaceStatus target, bool notify) =>
        Assert.Equal(notify, PlaceVisibility.NotifiesShop(current, target));

    [Theory]
    [InlineData(PlaceStatus.Active, true)]
    [InlineData(PlaceStatus.Hidden, false)]   // BR-PLC-16: không nhận đơn mới
    [InlineData(PlaceStatus.Pending, false)]
    public void BR_PLC_16_hidden_place_takes_no_new_bookings(PlaceStatus status, bool accepts) =>
        Assert.Equal(accepts, PlaceVisibility.AcceptsNewBookings(status));

    [Fact]
    public void BR_PLC_16_hiding_requires_reason()
    {
        var validator = new UpdatePlaceRequestValidator();
        UpdatePlaceRequest Req(string? status, string? reason) =>
            new(null, null, null, null, null, null, null, null, null, null, null, status, reason);
        Assert.False(validator.Validate(Req("hidden", null)).IsValid);
        Assert.False(validator.Validate(Req("hidden", "  ")).IsValid);
        Assert.True(validator.Validate(Req("hidden", "Sai địa chỉ")).IsValid);
        Assert.True(validator.Validate(Req("active", null)).IsValid);
    }

    [Fact]
    public void Place_hidden_notification_type_exists() =>
        Assert.True(Enum.IsDefined(NotificationType.PlaceHidden));
}

public class PolicyUrlSettingTests
{
    [Theory]
    [InlineData("\"https://lovespot.vn/policy/v2\"", true)]
    [InlineData("\"ftp://x/policy\"", false)]
    [InlineData("\"not a url\"", false)]
    [InlineData("1", false)]
    public void BR_ACC_02_policy_url_must_be_http_url(string json, bool valid) =>
        Assert.Equal(valid, SettingRules.Check(SettingKeys.PolicyUrl, JsonDocument.Parse(json).RootElement) is null);
}

public class ReactionTypeAdminTests
{
    [Theory]
    [InlineData("thich", "Thích", null, true)]
    [InlineData("muon_thu", "Muốn thử", "https://cdn.x/muon-thu.png", true)]
    [InlineData("Thich", "Thích", null, false)]      // mã chữ thường
    [InlineData("1abc", "x", null, false)]
    [InlineData("haha", " ", null, false)]
    [InlineData("haha", "Haha", "ftp://x/1.png", false)]
    public void BR_SOC_14_create_reaction_type(string code, string name, string? icon, bool valid) =>
        Assert.Equal(valid, new Lovespot.Business.Social.CreateReactionTypeRequestValidator()
            .Validate(new Lovespot.Business.Social.CreateReactionTypeRequest(code, name, icon)).IsValid);

    [Fact]
    public void BR_SOC_14_no_delete_endpoint_only_deactivate() =>
        Assert.DoesNotContain(typeof(Lovespot.Business.Social.IReactionTypeAdminService).GetMethods(), m => m.Name.Contains("Delete"));
}
