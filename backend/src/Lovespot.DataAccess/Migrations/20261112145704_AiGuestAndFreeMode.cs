using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-AI-19: lượt AI của Guest không có user_id, đếm theo client_ip_hash (HMAC của IP, không lưu IP gốc).
    /// BR-AI-18: giai đoạn miễn phí, chưa bán gói (billing.sales_enabled = false); Guest 3 lượt mỗi ngày mỗi IP.
    /// </summary>
    public partial class AiGuestAndFreeMode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "user_id",
                table: "ai_requests",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "client_ip_hash",
                table: "ai_requests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_ai_requests_client_ip_hash_created_at",
                table: "ai_requests",
                columns: new[] { "client_ip_hash", "created_at" },
                filter: "client_ip_hash IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ai_requests_user_or_client_ip",
                table: "ai_requests",
                sql: "user_id IS NOT NULL OR client_ip_hash IS NOT NULL");

            migrationBuilder.Sql("""
                INSERT INTO system_settings (key, value, description, updated_at) VALUES
                    ('billing.sales_enabled', to_jsonb(false), 'Có bán gói hay không; false là giai đoạn miễn phí (BR-AI-18)', now()),
                    ('ai.guest_daily_quota', to_jsonb(3), 'Số lượt AI mỗi ngày của Guest cho mỗi IP (BR-AI-19)', now())
                ON CONFLICT (key) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM system_settings WHERE key IN ('billing.sales_enabled', 'ai.guest_daily_quota');");

            // Lượt của Guest không có user_id, phải xóa trước khi đặt lại NOT NULL.
            migrationBuilder.Sql("DELETE FROM ai_requests WHERE user_id IS NULL;");

            migrationBuilder.DropIndex(
                name: "ix_ai_requests_client_ip_hash_created_at",
                table: "ai_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ai_requests_user_or_client_ip",
                table: "ai_requests");

            migrationBuilder.DropColumn(
                name: "client_ip_hash",
                table: "ai_requests");

            migrationBuilder.AlterColumn<Guid>(
                name: "user_id",
                table: "ai_requests",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
