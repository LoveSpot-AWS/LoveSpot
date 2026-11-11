using System.Text.Json;
using System.Text.Json.Nodes;
using Lovespot.Business.Accounts;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Admin.Restore;

/// <summary>Mâu thuẫn nghiệp vụ của dòng sau khi khôi phục.</summary>
/// <param name="FixColumn">Cột Admin đặt giá trị khác để gỡ mâu thuẫn; null khi không gỡ được (chỉ hủy).</param>
public sealed record BusinessIssue(string Code, string Message, string? FixColumn);

/// <param name="Target">Dòng sau khi khôi phục (đã áp các lựa chọn của Admin).</param>
/// <param name="Current">Dòng hiện tại; null khi đang thêm lại dòng đã xóa hẳn.</param>
public sealed record RestoreRowContext(string Table, JsonObject Target, JsonObject? Current);

/// <summary>
/// Loại xung đột thứ năm của BR-ADM-06: dòng khôi phục không được trái quy tắc nghiệp vụ hiện hành.
/// Không có lựa chọn "bỏ qua quy tắc"; Admin chỉ đặt giá trị khác (nếu gỡ được) hoặc hủy.
/// </summary>
public sealed class RestoreRules(
    IUserRepository users,
    IAccountCatalogRepository catalog,
    IPlaceRepository places,
    IShopRepository shops,
    IRelationshipRepository relationships,
    ISystemSettings settings,
    SettingValidator settingValidator,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<BusinessIssue>> CheckAsync(RestoreRowContext row, CancellationToken ct)
    {
        var t = row.Target;
        var issues = new List<BusinessIssue>();
        switch (row.Table)
        {
            case "users":
                // BR-ACC-14: Member phải đủ 18 tuổi.
                if (Str(row.Current, "role") == "member" && Date(t, "birth_date") is { } birth
                    && !AgePolicy.IsOldEnough(birth, VietnamTime.Today(clock)))
                {
                    issues.Add(new("underage", "Member phải đủ 18 tuổi (BR-ACC-14).", "birth_date"));
                }

                break;

            case "user_seeking_genders":
                // BR-ACC-05: chỉ Member tham gia ghép đôi.
                if (await users.GetAsync(Id(t, "user_id"), ct) is not { Role: UserRole.Member })
                {
                    issues.Add(new("not_member", "Chỉ Member có giới tính muốn tìm (BR-ACC-05).", null));
                }

                break;

            case "user_interests":
                if (await catalog.CountInterestTagsAsync([Int(t, "tag_id")], ct) != 1)
                {
                    issues.Add(new("not_interest_tag", "Tag không phải loại sở thích.", null));
                }

                break;

            case "place_tags":
                if (await places.CountPlaceTagsAsync([Int(t, "tag_id")], ct) != 1)
                {
                    issues.Add(new("not_place_tag", "Tag không phải loại nhãn địa điểm.", null));
                }

                break;

            case "places":
                if (IntOrNull(t, "price_min") is { } min && IntOrNull(t, "price_max") is { } max && max < min)
                {
                    issues.Add(new("price_range", "Giá cao nhất nhỏ hơn giá thấp nhất.", "price_max"));
                }

                break;

            case "posts":
            case "comments":
                // BR-SOC-12: bài và bình luận của tài khoản bị ban vĩnh viễn bị ẩn khỏi mọi danh sách.
                if (await users.GetAsync(Id(t, "user_id"), ct) is { Status: UserStatus.Banned })
                {
                    issues.Add(new("author_banned", "Tác giả đang bị ban vĩnh viễn (BR-SOC-12).", null));
                }

                break;

            case "saved_places":
                if (await places.GetByIdAsync(Id(t, "place_id"), ct) is not { Status: PlaceStatus.Active })
                {
                    issues.Add(new("place_not_active", "Địa điểm không còn hiển thị (BR-PLC-02).", null));
                }

                break;

            case "follows":
                // BR-MAT-11: chặn nhau thì follow hai chiều bị gỡ, nên không khôi phục follow.
                var follower = Id(t, "follower_id");
                Guid? followed = IdOrNull(t, "following_user_id");
                if (followed is null && IdOrNull(t, "following_shop_id") is { } shopId
                    && (await shops.GetOwnerIdsAsync([shopId], ct)).TryGetValue(shopId, out var owner))
                {
                    followed = owner;
                }

                if (followed is { } other && await relationships.IsBlockedEitherAsync(follower, other, ct))
                {
                    issues.Add(new("blocked", "Hai người đang chặn nhau (BR-MAT-11).", null));
                }

                break;

            case "packages":
                // BR-AI-03: gói Free đang cấu hình phải là gói người dùng, đang bán, giá 0.
                var freeId = await settings.GetRequiredAsync<int>(SettingKeys.FreePackageId, ct);
                if (Int(t, "id") == freeId)
                {
                    var package = new Package
                    {
                        Name = Str(t, "name") ?? string.Empty,
                        Target = Str(t, "target") == "shop" ? PackageTarget.Shop : PackageTarget.User,
                        Price = Int(t, "price"),
                        IsActive = t["is_active"]?.GetValue<bool>() ?? false,
                    };
                    if (SettingRules.CheckFreePackage(package) is { } error)
                    {
                        issues.Add(new("free_package", error, package.Price != 0 ? "price" : null));
                    }
                }

                break;

            case "system_settings":
                if (await settingValidator.ValidateAsync(
                        Str(t, "key") ?? string.Empty, JsonSerializer.SerializeToElement(t["value"]), ct) is { } invalid)
                {
                    issues.Add(new("setting_invalid", invalid, "value"));
                }

                break;

            case "bookings":
                if (Int(t, "party_size") < 1)
                {
                    issues.Add(new("party_size", "Số người phải từ 1.", "party_size"));
                }

                // Đơn còn mở (BR-BKG-17) không được dời giờ hẹn về quá khứ.
                if (Str(row.Current, "status") is "pending" or "confirmed"
                    && Str(t, "booking_time") != Str(row.Current, "booking_time")
                    && DateTime.Parse(Str(t, "booking_time")!).ToUniversalTime() <= clock.GetUtcNow().UtcDateTime)
                {
                    issues.Add(new("booking_time_past", "Đơn đang mở mà giờ hẹn đã qua.", "booking_time"));
                }

                break;
        }

        return issues;
    }

    private static string? Str(JsonObject? o, string key) =>
        o?[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static Guid Id(JsonObject o, string key) => Guid.Parse(Str(o, key)!);

    private static Guid? IdOrNull(JsonObject o, string key) => Str(o, key) is { } s ? Guid.Parse(s) : null;

    private static int Int(JsonObject o, string key) => o[key]?.GetValue<int>() ?? 0;

    private static int? IntOrNull(JsonObject o, string key) => o[key] is JsonValue v ? v.GetValue<int>() : null;

    private static DateOnly? Date(JsonObject o, string key) => Str(o, key) is { } s ? DateOnly.Parse(s) : null;
}
