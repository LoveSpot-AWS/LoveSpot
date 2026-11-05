namespace Lovespot.DataAccess.Entities;

// Module Admin (UC-ADM): system_settings (ERD bản 12). audit_logs tạo bằng db/sql/001_audit_logs.sql, không qua EF.

/// <summary>
/// Bảng system_settings: tham số vận hành dạng key–value, value là JSON (BR-ADM-12, SRS mục 12):
/// thời hạn thùng rác, ngưỡng no_show, ngưỡng Shop hủy đơn, bậc xử phạt, thời hạn lưu nhật ký…
/// Giá và số lượt AI của gói nằm ở packages. Mọi lần chỉnh được ghi nhật ký (record_id là key).
/// Theo ERD, bảng này không có created_at; updated_at được gán khi thêm và khi sửa.
/// </summary>
public class SystemSetting
{
    public required string Key { get; set; }

    /// <summary>Giá trị dạng JSON (jsonb).</summary>
    public required string Value { get; set; }

    public string? Description { get; set; }

    /// <summary>Admin chỉnh lần gần nhất; trống khi giá trị do script hay migration đặt.</summary>
    public Guid? UpdatedBy { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
