using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AccountDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_users_member_profile",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ux_shops_place_id_not_rejected",
                table: "shops");

            migrationBuilder.CreateTable(
                name: "banned_identifiers",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    value_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_banned_identifiers", x => x.id);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_member_profile",
                table: "users",
                sql: "role <> 'member' OR deleted_at IS NOT NULL OR (gender_id IS NOT NULL AND birth_date IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ux_shops_place_id_holding",
                table: "shops",
                column: "place_id",
                unique: true,
                filter: "status IN ('pending', 'approved')");

            migrationBuilder.CreateIndex(
                name: "ix_banned_identifiers_value_hash",
                table: "banned_identifiers",
                column: "value_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "banned_identifiers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_member_profile",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ux_shops_place_id_holding",
                table: "shops");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_member_profile",
                table: "users",
                sql: "role <> 'member' OR (gender_id IS NOT NULL AND birth_date IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ux_shops_place_id_not_rejected",
                table: "shops",
                column: "place_id",
                unique: true,
                filter: "status <> 'rejected'");
        }
    }
}
