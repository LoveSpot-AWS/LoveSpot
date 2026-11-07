using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-AI-03: gói Free giá 0, 3 lượt AI mỗi ngày, không hết hạn; người dùng mới được gán gói này.
    /// Id của gói lưu ở system_settings "billing.free_package_id" để Admin đổi được gói mặc định (BR-ADM-12).
    /// </summary>
    public partial class FreePackageSeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    free_id integer;
                BEGIN
                    SELECT id INTO free_id FROM packages
                    WHERE name = 'Free' AND target = 'user' AND price = 0
                    ORDER BY id LIMIT 1;

                    IF free_id IS NULL THEN
                        INSERT INTO packages (name, target, price, duration_days, ai_quota, is_active, created_at)
                        VALUES ('Free', 'user', 0, NULL, 3, true, now())
                        RETURNING id INTO free_id;
                    END IF;

                    INSERT INTO system_settings (key, value, description, updated_at)
                    VALUES ('billing.free_package_id', to_jsonb(free_id), 'Gói gán cho người dùng mới (BR-AI-03)', now())
                    ON CONFLICT (key) DO NOTHING;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Gói Free đã có người đăng ký thì khóa ngoại (Restrict) chặn xóa gói.
            migrationBuilder.Sql("""
                DELETE FROM system_settings WHERE key = 'billing.free_package_id';
                DELETE FROM packages WHERE name = 'Free' AND target = 'user' AND price = 0;
                """);
        }
    }
}
