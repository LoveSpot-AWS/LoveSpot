using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// BR-MAT-05: mỗi người tự bật công khai phần của mình; Couple chỉ hiện khi cả hai cùng bật.
    /// Thay couples.is_public bằng user1_public, user2_public. Dòng cũ đã công khai thì giữ công khai cho cả hai.
    /// </summary>
    public partial class CouplePublicPerUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "user1_public",
                table: "couples",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "user2_public",
                table: "couples",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE couples SET user1_public = is_public, user2_public = is_public WHERE is_public;");

            migrationBuilder.DropColumn(
                name: "is_public",
                table: "couples");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_public",
                table: "couples",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE couples SET is_public = user1_public AND user2_public;");

            migrationBuilder.DropColumn(
                name: "user1_public",
                table: "couples");

            migrationBuilder.DropColumn(
                name: "user2_public",
                table: "couples");
        }
    }
}
