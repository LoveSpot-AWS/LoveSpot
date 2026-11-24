using System.Text.Json;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Common;

/// <summary>Khóa tham số trong system_settings (BR-ADM-12).</summary>
public static class SettingKeys
{
    /// <summary>Id gói gán cho người dùng mới (BR-AI-03). Seed bởi migration FreePackageSeed.</summary>
    public const string FreePackageId = "billing.free_package_id";

    /// <summary>Phiên bản điều khoản và chính sách dữ liệu hiện hành (BR-ACC-02). Admin đặt.</summary>
    public const string PolicyVersion = "accounts.policy_version";

    /// <summary>URL văn bản điều khoản và chính sách dữ liệu của phiên bản hiện hành (BR-ACC-02). Admin đặt.</summary>
    public const string PolicyUrl = "accounts.policy_url";

    /// <summary>Số phút chờ thanh toán trước khi hỏi lại cổng (BR-AI-14). Seed bởi migration BillingSeed.</summary>
    public const string PendingPaymentTimeoutMinutes = "billing.pending_payment_timeout_minutes";

    /// <summary>Giờ hẹn phải sau thời điểm đặt ít nhất ngần này phút (BR-BKG-17). Seed bởi migration BookingsSeed.</summary>
    public const string BookingMinLeadMinutes = "bookings.min_lead_minutes";

    /// <summary>Giờ hẹn không quá ngần này ngày tới (BR-BKG-17). Seed bởi migration BookingsSeed.</summary>
    public const string BookingMaxAdvanceDays = "bookings.max_advance_days";

    /// <summary>BR-MOD-17: số lần khách không đến trong cửa sổ để tự gắn cờ. Seed bởi migration ModerationNotes.</summary>
    public const string NoShowFlagThreshold = "moderation.no_show_flag_threshold";

    public const string NoShowWindowDays = "moderation.no_show_window_days";

    /// <summary>BR-MOD-17: số lần Shop hủy đơn đã xác nhận trong cửa sổ để tự gắn cờ.</summary>
    public const string ShopCancelFlagThreshold = "moderation.shop_cancel_flag_threshold";

    public const string ShopCancelWindowDays = "moderation.shop_cancel_window_days";

    /// <summary>BR-MOD-06: số tháng gần nhất dùng để đếm số lần vi phạm (mặc định 12). Seed bởi migration SanctionLiftType.</summary>
    public const string ViolationWindowMonths = "moderation.violation_window_months";

    /// <summary>BR-AI-18: có bán gói hay không; false (giai đoạn miễn phí) thì không có gói để mua. Seed bởi migration AiGuestAndFreeMode.</summary>
    public const string SalesEnabled = "billing.sales_enabled";

    /// <summary>
    /// BR-AI-02: số yêu cầu gợi ý địa điểm và tạo plan tối đa mỗi phút (Member theo tài khoản, Guest theo IP), chống spam; không
    /// còn giới hạn lượt theo ngày. Seed bởi migration AiRateLimitSetting (thay ai.guest_daily_quota).
    /// </summary>
    public const string AiRateLimitPerMinute = "ai.rate_limit_per_minute";
}

/// <summary>Đọc tham số vận hành và đổi từ JSON sang kiểu .NET.</summary>
public interface ISystemSettings
{
    /// <summary>Ném AppException SYS_SETTING_MISSING khi tham số chưa được đặt.</summary>
    Task<T> GetRequiredAsync<T>(string key, CancellationToken ct);

    /// <summary>default khi tham số chưa được đặt.</summary>
    Task<T?> GetOptionalAsync<T>(string key, CancellationToken ct);
}

public sealed class SystemSettings(ISystemSettingRepository settings) : ISystemSettings
{
    public async Task<T?> GetOptionalAsync<T>(string key, CancellationToken ct) =>
        await settings.GetValueAsync(key, ct) is { } json ? JsonSerializer.Deserialize<T>(json) : default;

    public async Task<T> GetRequiredAsync<T>(string key, CancellationToken ct)
    {
        var json = await settings.GetValueAsync(key, ct);
        var value = json is null ? default : JsonSerializer.Deserialize<T>(json);
        return value ?? throw new AppException(
            "SYS_SETTING_MISSING", $"Hệ thống chưa cấu hình tham số {key}.", statusCode: 500);
    }
}

/// <summary>Giờ hệ thống tính theo giờ Việt Nam (UTC+7, không đổi giờ mùa hè); dữ liệu vẫn lưu UTC (SRS mục 1).</summary>
public static class VietnamTime
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    public static DateOnly Today(TimeProvider clock) =>
        DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Offset).DateTime);

    /// <summary>0 giờ (giờ Việt Nam) của một ngày, đổi ra UTC. Ví dụ 0 giờ ngày 9/11 là 17 giờ UTC ngày 8/11.</summary>
    public static DateTime StartOfDayUtc(DateOnly day) =>
        DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);
}
