using System.Text.Json;
using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Social;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Admin;

/// <param name="UpdatedByName">Họ tên người sửa gần nhất (null khi do migration, hệ thống đặt).</param>
/// <param name="LastReason">Lý do của lần sửa gần nhất, lấy từ audit_logs (BR-ADM-15).</param>
/// <param name="Editable">Admin chỉnh được trên web quản trị.</param>
/// <param name="Constraint">Miền giá trị hợp lệ để hiển thị, ví dụ "Số nguyên từ 1 đến 100".</param>
public sealed record SettingDto(
    string Key,
    JsonElement Value,
    string? Description,
    Guid? UpdatedBy,
    DateTime UpdatedAt,
    string? UpdatedByName,
    string? LastReason,
    bool Editable,
    string? Constraint);

/// <param name="Reason">Bắt buộc (BR-ADM-15), ghi vào audit_logs.reason.</param>
public sealed record UpdateSettingRequest(JsonElement Value, string? Reason);

public sealed class UpdateSettingRequestValidator : AbstractValidator<UpdateSettingRequest>
{
    public UpdateSettingRequestValidator()
    {
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Cần nhập lý do.").MaximumLength(1000);
    }
}

/// <summary>
/// Kiểm tra giá trị từng tham số vận hành (BR-ADM-12). Dùng chung cho chỉnh tham số và khôi phục tham số từ nhật ký,
/// để không có đường nào đặt được giá trị sai.
/// </summary>
public static class SettingRules
{
    private sealed record Rule(Func<JsonElement, string?> Check, string Hint);

    private static Rule Int(int min, int max) => new(v =>
        v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n >= min && n <= max
            ? null : $"Phải là số nguyên từ {min} đến {max}.",
        max == int.MaxValue ? $"Số nguyên từ {min}" : $"Số nguyên từ {min} đến {max}");

    private static readonly Dictionary<string, Rule> Rules = new()
    {
        [SettingKeys.FreePackageId] = Int(1, int.MaxValue),
        [SettingKeys.PolicyVersion] = new(v =>
            v.ValueKind == JsonValueKind.String && v.GetString()!.Trim() is { Length: > 0 and <= 50 } s && s == v.GetString()
                ? null : "Phải là chuỗi 1–50 ký tự, không có khoảng trắng ở hai đầu.",
            "Chuỗi 1–50 ký tự, không có khoảng trắng ở hai đầu"),
        [SettingKeys.PolicyUrl] = new(v =>
            v.ValueKind == JsonValueKind.String && v.GetString()!.Length <= 500
            && Uri.TryCreate(v.GetString(), UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http")
                ? null : "Phải là URL http hoặc https, tối đa 500 ký tự.",
            "URL http hoặc https, tối đa 500 ký tự"),
        [PostService.TrashRetentionDaysKey] = Int(1, 365),
        [SettingKeys.PendingPaymentTimeoutMinutes] = Int(1, 1440),
        [SettingKeys.BookingMinLeadMinutes] = Int(0, 1440),
        [SettingKeys.BookingMaxAdvanceDays] = Int(1, 365),
        [SettingKeys.NoShowFlagThreshold] = Int(1, 100),
        [SettingKeys.NoShowWindowDays] = Int(1, 365),
        [SettingKeys.ShopCancelFlagThreshold] = Int(1, 100),
        [SettingKeys.ShopCancelWindowDays] = Int(1, 365),
        [SettingKeys.ViolationWindowMonths] = Int(1, 120),
        [SettingKeys.SalesEnabled] = new(v =>
            v.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : "Phải là true hoặc false.",
            "true (đang bán gói) hoặc false (không bán gói)"),
        [SettingKeys.AiRateLimitPerMinute] = Int(1, 100),
    };

    public static bool IsEditable(string key) => Rules.ContainsKey(key);

    /// <summary>Miền giá trị để hiển thị; null khi tham số không chỉnh được.</summary>
    public static string? Hint(string key) => Rules.TryGetValue(key, out var rule) ? rule.Hint : null;

    /// <summary>Lỗi của riêng giá trị (kiểu, khoảng); null khi hợp lệ. Key không chỉnh được thì báo lỗi.</summary>
    public static string? Check(string key, JsonElement value) =>
        Rules.TryGetValue(key, out var rule) ? rule.Check(value) : "Tham số này không chỉnh được.";

    /// <summary>BR-BKG-17: thời gian đặt trước tối thiểu phải nhỏ hơn khoảng đặt trước tối đa.</summary>
    public static string? CheckBookingWindow(int minLeadMinutes, int maxAdvanceDays) =>
        minLeadMinutes < maxAdvanceDays * 1440 ? null : "Thời gian đặt trước tối thiểu phải nhỏ hơn khoảng đặt trước tối đa.";

    /// <summary>BR-AI-03: gói Free gán cho người dùng mới phải là gói người dùng, đang bán, giá 0.</summary>
    public static string? CheckFreePackage(Package? package) =>
        package is { Target: PackageTarget.User, IsActive: true, Price: 0 }
            ? null : "Gói Free phải là gói dành cho người dùng, đang bán và có giá 0.";
}

/// <summary>Phần kiểm tra cần đọc dữ liệu khác (gói, cặp tham số đặt chỗ); dùng chung với khôi phục.</summary>
public sealed class SettingValidator(ISystemSettingRepository settings, IBillingRepository billing)
{
    /// <returns>Lỗi đầu tiên, hoặc null khi hợp lệ.</returns>
    public async Task<string?> ValidateAsync(string key, JsonElement value, CancellationToken ct)
    {
        if (SettingRules.Check(key, value) is { } error)
        {
            return error;
        }

        switch (key)
        {
            case SettingKeys.FreePackageId:
                return SettingRules.CheckFreePackage(await billing.GetPackageAsync(value.GetInt32(), ct));
            case SettingKeys.BookingMinLeadMinutes:
                return SettingRules.CheckBookingWindow(value.GetInt32(), await GetIntAsync(SettingKeys.BookingMaxAdvanceDays, ct));
            case SettingKeys.BookingMaxAdvanceDays:
                return SettingRules.CheckBookingWindow(await GetIntAsync(SettingKeys.BookingMinLeadMinutes, ct), value.GetInt32());
            default:
                return null;
        }
    }

    private async Task<int> GetIntAsync(string key, CancellationToken ct) =>
        await settings.GetValueAsync(key, ct) is { } json ? JsonSerializer.Deserialize<int>(json) : 0;
}

public interface ISettingsService
{
    Task<IReadOnlyList<SettingDto>> ListAsync(CancellationToken ct);
    Task<SettingDto> UpdateAsync(string key, UpdateSettingRequest request, CancellationToken ct);
}

/// <summary>
/// BR-ADM-12, BR-ADM-15: Admin chỉnh tham số vận hành, không cần triển khai lại; bắt buộc lý do; trigger ghi nhật ký
/// (record_id là key). Đổi accounts.policy_version thì người dùng phải đồng ý lại ở lần đăng nhập kế tiếp
/// (xem ConsentPolicy). Giá và số lượt AI của gói chỉnh ở /api/admin/packages.
/// </summary>
public sealed class SettingsService(
    ISystemSettingRepository settings,
    IAuditLogRepository auditLogs,
    IUserRepository users,
    SettingValidator settingValidator,
    IExclusiveLock locks,
    IAuditActorScope auditActor,
    ICurrentUser currentUser,
    TimeProvider clock,
    IValidator<UpdateSettingRequest> validator) : ISettingsService
{
    /// <summary>Chỉnh tham số lần lượt, để phép kiểm tra cặp tham số (BR-BKG-17) không bị hai request cùng lúc vượt qua.</summary>
    public const long SettingsLockKey = 7101;

    /// <summary>BR-ADM-12: mọi tham số, kèm lần sửa gần nhất (ai sửa, lúc nào, lý do) và miền giá trị.</summary>
    public async Task<IReadOnlyList<SettingDto>> ListAsync(CancellationToken ct) =>
        await ToDtosAsync(await settings.ListAsync(ct), ct);

    public async Task<SettingDto> UpdateAsync(string key, UpdateSettingRequest request, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        SystemSetting? setting = null;
        auditActor.WithReason(request.Reason!.Trim());
        await locks.RunAsync(SettingsLockKey, async c =>
        {
            setting = await settings.GetForUpdateAsync(key, c);
            if (!SettingRules.IsEditable(key))
            {
                throw setting is null
                    ? new NotFoundException("ADM_SETTING_NOT_FOUND", "Không tìm thấy tham số.")
                    : new AppException("ADM_SETTING_NOT_EDITABLE", "Tham số này không chỉnh được.");
            }

            // Tham số chỉnh được mà môi trường chưa có dòng (ví dụ accounts.policy_version lần đầu) thì tạo mới.
            if (setting is null)
            {
                setting = new SystemSetting { Key = key, Value = "null" };
                settings.Add(setting);
            }

            if (await settingValidator.ValidateAsync(key, request.Value, c) is { } error)
            {
                throw new AppException("ADM_SETTING_INVALID", error);
            }

            setting.Value = request.Value.GetRawText();
            setting.UpdatedBy = currentUser.UserId;
            setting.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        }, ct);

        return (await ToDtosAsync([setting!], ct))[0];
    }

    private async Task<IReadOnlyList<SettingDto>> ToDtosAsync(IReadOnlyList<SystemSetting> rows, CancellationToken ct)
    {
        var reasons = (await auditLogs.ListLatestPerRecordAsync("system_settings", ct))
            .Where(l => l.RecordId is not null).ToDictionary(l => l.RecordId!, l => l.Reason);
        var editorIds = rows.Where(r => r.UpdatedBy is not null).Select(r => r.UpdatedBy!.Value).Distinct().ToList();
        var editors = editorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await users.GetManyAsync(editorIds, ct)).ToDictionary(u => u.Id, u => u.FullName);
        return rows.Select(r => new SettingDto(
            r.Key, JsonDocument.Parse(r.Value).RootElement.Clone(), r.Description, r.UpdatedBy, r.UpdatedAt,
            r.UpdatedBy is { } by ? editors.GetValueOrDefault(by) : null,
            reasons.GetValueOrDefault(r.Key),
            SettingRules.IsEditable(r.Key),
            SettingRules.Hint(r.Key))).ToList();
    }
}
