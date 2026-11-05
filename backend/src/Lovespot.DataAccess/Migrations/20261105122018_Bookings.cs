using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class Bookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    booking_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    party_size = table.Column<int>(type: "integer", nullable: false),
                    deposit_amount = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    cancelled_by = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bookings", x => x.id);
                    table.CheckConstraint("ck_bookings_cancelled_by", "(status = 'cancelled') = (cancelled_by IS NOT NULL)");
                    table.CheckConstraint("ck_bookings_deposit_amount", "deposit_amount >= 0");
                    table.CheckConstraint("ck_bookings_party_size", "party_size > 0");
                    table.CheckConstraint("ck_bookings_shop_cancel_reason", "cancelled_by IS DISTINCT FROM 'shop' OR cancel_reason IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_bookings_plan_items_plan_item_id",
                        column: x => x.plan_item_id,
                        principalTable: "plan_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bookings_shops_shop_id",
                        column: x => x.shop_id,
                        principalTable: "shops",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bookings_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bookings_shop_id_booking_time",
                table: "bookings",
                columns: new[] { "shop_id", "booking_time" });

            migrationBuilder.CreateIndex(
                name: "ix_bookings_status_booking_time",
                table: "bookings",
                columns: new[] { "status", "booking_time" });

            migrationBuilder.CreateIndex(
                name: "ix_bookings_user_id_booking_time",
                table: "bookings",
                columns: new[] { "user_id", "booking_time" });

            migrationBuilder.CreateIndex(
                name: "ux_bookings_plan_item_not_cancelled",
                table: "bookings",
                column: "plan_item_id",
                unique: true,
                filter: "plan_item_id IS NOT NULL AND status <> 'cancelled'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bookings");
        }
    }
}
