using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-BKG-17: giờ hẹn sau thời điểm đặt ít nhất 30 phút, không quá 90 ngày tới; Admin chỉnh được (BR-ADM-12).
    /// </summary>
    public partial class BookingsSeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO system_settings (key, value, description, updated_at) VALUES
                    ('bookings.min_lead_minutes', to_jsonb(30), 'Giờ hẹn phải sau thời điểm đặt ít nhất ngần này phút (BR-BKG-17)', now()),
                    ('bookings.max_advance_days', to_jsonb(90), 'Giờ hẹn không quá ngần này ngày tới (BR-BKG-17)', now())
                ON CONFLICT (key) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM system_settings WHERE key IN ('bookings.min_lead_minutes', 'bookings.max_advance_days');");
        }
    }
}
