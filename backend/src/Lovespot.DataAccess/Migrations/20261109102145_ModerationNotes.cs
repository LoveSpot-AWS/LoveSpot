using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-MOD-16: reports.resolution_note, appeals.response (bắt buộc khi xử lý, bác báo cáo, từ chối kháng nghị).
    /// BR-MOD-15: 7 loại lỗi ban đầu. BR-MOD-17: ngưỡng tự gắn cờ trong system_settings (Admin chỉnh được).
    /// BR-MOD-12: notifications.type thêm report_result, target_type thêm report (varchar, không đổi cấu trúc).
    /// </summary>
    public partial class ModerationNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "resolution_note",
                table: "reports",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "response",
                table: "appeals",
                type: "text",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_reports_resolution_note",
                table: "reports",
                sql: "status = 'open' OR resolution_note IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_appeals_response",
                table: "appeals",
                sql: "status <> 'rejected' OR response IS NOT NULL");

            migrationBuilder.Sql("""
                INSERT INTO violation_types (name, severity, default_action, created_at) VALUES
                    ('Spam', 'low', 'warning', now()),
                    ('Nội dung không phù hợp', 'medium', 'warning', now()),
                    ('Quấy rối', 'medium', 'suspend', now()),
                    ('Giả mạo', 'high', 'suspend', now()),
                    ('Không đến nhiều lần', 'low', 'warning', now()),
                    ('Shop hủy đơn nhiều lần', 'medium', 'warning', now()),
                    ('Lừa đảo', 'critical', 'ban', now())
                ON CONFLICT (name) DO NOTHING;

                INSERT INTO system_settings (key, value, description, updated_at) VALUES
                    ('moderation.no_show_flag_threshold', to_jsonb(3), 'Số lần khách không đến để tự gắn cờ (BR-MOD-17)', now()),
                    ('moderation.no_show_window_days', to_jsonb(90), 'Số ngày tính số lần không đến (BR-MOD-17)', now()),
                    ('moderation.shop_cancel_flag_threshold', to_jsonb(3), 'Số lần Shop hủy đơn đã xác nhận để tự gắn cờ (BR-MOD-17)', now()),
                    ('moderation.shop_cancel_window_days', to_jsonb(30), 'Số ngày tính số lần Shop hủy đơn (BR-MOD-17)', now())
                ON CONFLICT (key) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Loại lỗi đã được dùng trong xử phạt thì khóa ngoại (Restrict) chặn xóa.
            migrationBuilder.Sql("""
                DELETE FROM system_settings WHERE key LIKE 'moderation.%';
                DELETE FROM violation_types WHERE name IN ('Spam', 'Nội dung không phù hợp', 'Quấy rối', 'Giả mạo',
                    'Không đến nhiều lần', 'Shop hủy đơn nhiều lần', 'Lừa đảo');
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_reports_resolution_note",
                table: "reports");

            migrationBuilder.DropCheckConstraint(
                name: "ck_appeals_response",
                table: "appeals");

            migrationBuilder.DropColumn(
                name: "resolution_note",
                table: "reports");

            migrationBuilder.DropColumn(
                name: "response",
                table: "appeals");
        }
    }
}
