using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-SOC-14: năm loại reaction ban đầu; Admin quản lý danh sách sau.
    /// BR-SOC-07: bài trong thùng rác khôi phục được trong 30 ngày, tham số social.trash_retention_days (Admin chỉnh được).
    /// BR-SOC-13: thông báo loại repost. notifications.type là varchar không có CHECK nên không cần đổi cấu trúc.
    /// </summary>
    public partial class SocialSeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO reaction_types (code, name, icon_url, is_active, created_at) VALUES
                    ('like', 'Thích', NULL, true, now()),
                    ('love', 'Yêu thích', NULL, true, now()),
                    ('yummy', 'Ngon', NULL, true, now()),
                    ('want_to_try', 'Muốn thử', NULL, true, now()),
                    ('haha', 'Haha', NULL, true, now())
                ON CONFLICT (code) DO NOTHING;

                INSERT INTO system_settings (key, value, description, updated_at)
                VALUES ('social.trash_retention_days', to_jsonb(30), 'Số ngày khôi phục được bài trong thùng rác (BR-SOC-07)', now())
                ON CONFLICT (key) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Loại reaction đã được dùng thì khóa ngoại (Restrict) chặn xóa.
            migrationBuilder.Sql("""
                DELETE FROM system_settings WHERE key = 'social.trash_retention_days';
                DELETE FROM reaction_types WHERE code IN ('like', 'love', 'yummy', 'want_to_try', 'haha');
                """);
        }
    }
}
