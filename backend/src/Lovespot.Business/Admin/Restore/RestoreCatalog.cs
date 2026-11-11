namespace Lovespot.Business.Admin.Restore;

/// <param name="Excluded">Cột không khôi phục (BR-ADM-07, BR-ADM-16): giữ giá trị hiện tại.</param>
/// <param name="AllowInsert">Được thêm lại dòng đã xóa hẳn. Bảng có cột không khôi phục thì không, vì dòng thêm lại sẽ mang
/// luôn giá trị cũ của các cột đó.</param>
public sealed record RestorableTable(string Name, IReadOnlyCollection<string> Excluded, bool AllowInsert);

/// <summary>
/// BR-ADM-16, BR-ADM-07, BR-ADM-11: bảng nào khôi phục được từ nhật ký, cột nào không.
/// Bảng không có trong danh sách thì không khôi phục: thanh toán, đăng ký gói, sự đồng ý chính sách, Couple, chặn, match,
/// kết nối, báo cáo, xử phạt, kháng nghị, cuộc trò chuyện; và các bảng không ghi nhật ký (BR-ADM-09).
/// </summary>
public static class RestoreCatalog
{
    /// <summary>Luôn đặt lại bằng now() khi sửa dòng, không lấy từ nhật ký.</summary>
    public const string UpdatedAt = "updated_at";

    private static RestorableTable T(string name, params string[] excluded) => new(name, excluded, excluded.Length == 0);

    private static readonly Dictionary<string, RestorableTable> Tables = new[]
    {
        // Hồ sơ người dùng, không gồm trạng thái, vai trò (BR-ADM-07); deleted_at đi theo xóa tài khoản (BR-ACC-09).
        T("users", "status", "role", "deactivated_at", "cognito_sub", "deleted_at"),
        T("user_interests"),
        T("user_seeking_genders"),
        T("genders"),
        T("categories"),
        T("tags"),
        T("places"),
        T("place_images"),
        T("place_tags"),
        // Shop, không gồm trạng thái duyệt (BR-ADM-16).
        T("shops", "status", "approved_by", "approved_at", "reject_reason"),
        T("posts"),
        T("post_images"),
        T("comments"),
        T("mentions"),
        T("saved_posts"),
        T("saved_places"),
        T("follows"),
        T("date_plans"),
        T("plan_items"),
        T("packages"),
        T("violation_types"),
        T("reaction_types"),
        T("system_settings"),
        // Đơn đặt chỗ, không gồm trạng thái (BR-ADM-07) và các cột đi theo trạng thái.
        T("bookings", "status", "cancelled_by", "cancel_reason", "confirmed_at", "cancelled_at"),
    }.ToDictionary(t => t.Name);

    private static readonly Dictionary<string, string> NotRestorableReasons = new()
    {
        ["payments"] = "Thanh toán đi qua cổng thanh toán (BR-ADM-07).",
        ["subscriptions"] = "Đăng ký gói đi qua cổng thanh toán (BR-ADM-07).",
        ["consents"] = "Sự đồng ý chính sách đi qua quy trình đồng ý (BR-ADM-07).",
        ["couples"] = "Trạng thái Couple chỉ ghi nhật ký, không khôi phục (BR-ADM-11).",
        ["blocks"] = "Chặn đi qua quy trình chặn, bỏ chặn (BR-ADM-16).",
        ["matches"] = "Match đi qua quy trình ghép đôi (BR-ADM-16).",
        ["connections"] = "Kết nối đi qua quy trình kết nối (BR-ADM-16).",
        ["reports"] = "Báo cáo đi qua quy trình xử lý báo cáo (BR-ADM-16).",
        ["user_sanctions"] = "Xử phạt đi qua quy trình xử phạt, gỡ xử phạt (BR-ADM-16).",
        ["appeals"] = "Kháng nghị đi qua quy trình kháng nghị (BR-ADM-16).",
        ["conversations"] = "Cuộc trò chuyện không khôi phục (BR-ADM-16).",
    };

    public static RestorableTable? Find(string table) => Tables.GetValueOrDefault(table);

    public static IReadOnlyCollection<string> TableNames => Tables.Keys;

    /// <summary>Lý do một dòng nhật ký không khôi phục được; null khi được.</summary>
    /// <param name="action">insert, update, delete, restore.</param>
    /// <param name="hasOldData">Dòng nhật ký có dữ liệu trước khi đổi.</param>
    public static string? WhyNotRestorable(string table, string action, bool hasOldData)
    {
        if (Find(table) is null)
        {
            return NotRestorableReasons.GetValueOrDefault(table) ?? "Bảng này không khôi phục được từ nhật ký (BR-ADM-16).";
        }

        // BR-ADM-16: chỉ đưa dữ liệu đã sửa hoặc đã xóa về lại, không hoàn tác việc thêm mới.
        return hasOldData && action is "update" or "delete" or "restore"
            ? null
            : "Chỉ khôi phục được thay đổi sửa hoặc xóa, không hoàn tác việc thêm mới (BR-ADM-16).";
    }
}
