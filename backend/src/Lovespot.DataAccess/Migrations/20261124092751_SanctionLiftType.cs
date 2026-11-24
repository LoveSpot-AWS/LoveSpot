using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-MOD-06, BR-MOD-07 (24/11/2026): gỡ xử phạt có loại gỡ, Xử sai (không tính vào số lần vi phạm) hoặc Gỡ sớm (vẫn tính).
    /// Dữ liệu cũ: xử phạt đã gỡ do kháng nghị được chấp nhận ghi wrong_decision, các lần gỡ khác ghi early_lift. Thêm tham số
    /// moderation.violation_window_months = 12 (đếm vi phạm trong 12 tháng gần nhất); đã có thì giữ giá trị đó.
    /// </summary>
    public partial class SanctionLiftType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "lift_type",
                table: "user_sanctions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE user_sanctions s
                SET lift_type = CASE
                    WHEN EXISTS (SELECT 1 FROM appeals a WHERE a.sanction_id = s.id AND a.status = 'accepted') THEN 'wrong_decision'
                    ELSE 'early_lift'
                END
                WHERE s.lifted_at IS NOT NULL;

                INSERT INTO system_settings (key, value, description, updated_at) VALUES
                    ('moderation.violation_window_months', to_jsonb(12),
                     'Số tháng gần nhất dùng để đếm số lần vi phạm hiển thị cho Staff (BR-MOD-06)', now())
                ON CONFLICT (key) DO NOTHING;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_sanctions_lift_type",
                table: "user_sanctions",
                sql: "(lifted_at IS NULL) = (lift_type IS NULL) AND (lift_type IS NULL OR lift_type IN ('wrong_decision', 'early_lift'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_user_sanctions_lift_type",
                table: "user_sanctions");

            migrationBuilder.DropColumn(
                name: "lift_type",
                table: "user_sanctions");

            migrationBuilder.Sql("DELETE FROM system_settings WHERE key = 'moderation.violation_window_months';");
        }
    }
}
