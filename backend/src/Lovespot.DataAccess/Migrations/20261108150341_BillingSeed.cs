using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-AI-14: thanh toán chờ quá 30 phút thì hỏi lại cổng; tham số billing.pending_payment_timeout_minutes (Admin chỉnh được).
    /// subscriptions.status thêm pending (Bàn giao): cột varchar không có CHECK nên không đổi cấu trúc.
    /// </summary>
    public partial class BillingSeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO system_settings (key, value, description, updated_at)
                VALUES ('billing.pending_payment_timeout_minutes', to_jsonb(30),
                        'Số phút chờ thanh toán trước khi hỏi lại cổng (BR-AI-14)', now())
                ON CONFLICT (key) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM system_settings WHERE key = 'billing.pending_payment_timeout_minutes';");
        }
    }
}
