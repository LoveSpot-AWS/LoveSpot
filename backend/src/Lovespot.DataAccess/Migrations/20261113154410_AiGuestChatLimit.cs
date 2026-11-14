using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AiGuestChatLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // BR-AI-22: Guest được 10 tin trợ lý chat mỗi ngày cho mỗi IP, hết thì phải đăng nhập; Admin chỉnh được (BR-ADM-12).
            migrationBuilder.Sql("""
                INSERT INTO system_settings (key, value, description, updated_at) VALUES
                    ('ai.guest_chat_daily_limit', to_jsonb(10), 'Số tin trợ lý chat mỗi ngày của Guest cho mỗi IP, hết thì phải đăng nhập (BR-AI-22)', now())
                ON CONFLICT (key) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM system_settings WHERE key = 'ai.guest_chat_daily_limit';");
        }
    }
}
