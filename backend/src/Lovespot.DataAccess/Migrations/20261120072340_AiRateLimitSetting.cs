using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-AI-02 (20/11/2026): không giới hạn lượt AI, chỉ giới hạn tốc độ. Thêm ai.rate_limit_per_minute = 5, xóa
    /// ai.guest_daily_quota. Chỉ đổi dữ liệu, không đổi cấu trúc bảng; packages.ai_quota giữ cột nhưng không đọc nữa.
    /// Đã có tham số (Admin đặt trước) thì giữ giá trị đó.
    /// </summary>
    public partial class AiRateLimitSetting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO system_settings (key, value, description, updated_at) VALUES
                    ('ai.rate_limit_per_minute', to_jsonb(5),
                     'Số yêu cầu AI gợi ý và tạo plan tối đa mỗi phút; Member theo tài khoản, Guest theo IP (BR-AI-02)', now())
                ON CONFLICT (key) DO NOTHING;
                DELETE FROM system_settings WHERE key = 'ai.guest_daily_quota';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO system_settings (key, value, description, updated_at) VALUES
                    ('ai.guest_daily_quota', to_jsonb(3), 'Số lượt AI mỗi ngày của Guest cho mỗi IP (BR-AI-19)', now())
                ON CONFLICT (key) DO NOTHING;
                DELETE FROM system_settings WHERE key = 'ai.rate_limit_per_minute';
                """);
        }
    }
}
