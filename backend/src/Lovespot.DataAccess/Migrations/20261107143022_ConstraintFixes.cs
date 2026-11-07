using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class ConstraintFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_posts_rating",
                table: "posts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_conversations_participants",
                table: "conversations");

            migrationBuilder.DropIndex(
                name: "ux_bookings_plan_item_not_cancelled",
                table: "bookings");

            migrationBuilder.CreateIndex(
                name: "ux_subscriptions_user_active",
                table: "subscriptions",
                column: "user_id",
                unique: true,
                filter: "status = 'active'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_posts_rating",
                table: "posts",
                sql: "rating IS NULL OR (post_type = 'review' AND shop_id IS NULL AND rating BETWEEN 1 AND 5)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_conversations_participants",
                table: "conversations",
                sql: "(type = 'direct' AND user2_id IS NOT NULL AND shop_id IS NULL AND user1_id <> user2_id) OR (type = 'shop' AND shop_id IS NOT NULL AND user2_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ux_bookings_plan_item_open",
                table: "bookings",
                column: "plan_item_id",
                unique: true,
                filter: "plan_item_id IS NOT NULL AND status NOT IN ('cancelled', 'rejected')");

            // BR-ACC-03: Phase 1 chỉ có Nam và Nữ. Không ghi id để chuỗi identity vẫn đúng khi thêm giới tính sau này.
            migrationBuilder.Sql("INSERT INTO genders (name) VALUES ('Nam'), ('Nữ') ON CONFLICT (name) DO NOTHING;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Đã có người dùng trỏ tới giới tính thì khóa ngoại (Restrict) chặn xóa.
            migrationBuilder.Sql("DELETE FROM genders WHERE name IN ('Nam', 'Nữ');");

            migrationBuilder.DropIndex(
                name: "ux_subscriptions_user_active",
                table: "subscriptions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_posts_rating",
                table: "posts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_conversations_participants",
                table: "conversations");

            migrationBuilder.DropIndex(
                name: "ux_bookings_plan_item_open",
                table: "bookings");

            migrationBuilder.AddCheckConstraint(
                name: "ck_posts_rating",
                table: "posts",
                sql: "rating IS NULL OR (post_type = 'review' AND shop_id IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_conversations_participants",
                table: "conversations",
                sql: "(type = 'direct' AND user2_id IS NOT NULL AND shop_id IS NULL AND user1_id <> user2_id) OR (type = 'shop' AND shop_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ux_bookings_plan_item_not_cancelled",
                table: "bookings",
                column: "plan_item_id",
                unique: true,
                filter: "plan_item_id IS NOT NULL AND status <> 'cancelled'");
        }
    }
}
