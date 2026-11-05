using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class Relationships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "blocks",
                columns: table => new
                {
                    blocker_id = table.Column<Guid>(type: "uuid", nullable: false),
                    blocked_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blocks", x => new { x.blocker_id, x.blocked_id });
                    table.CheckConstraint("ck_blocks_not_self", "blocker_id <> blocked_id");
                    table.ForeignKey(
                        name: "fk_blocks_users_blocked_id",
                        column: x => x.blocked_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_blocks_users_blocker_id",
                        column: x => x.blocker_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "connections",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    requester_id = table.Column<Guid>(type: "uuid", nullable: false),
                    addressee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    responded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ended_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_connections", x => x.id);
                    table.CheckConstraint("ck_connections_not_self", "requester_id <> addressee_id");
                    table.ForeignKey(
                        name: "fk_connections_users_addressee_id",
                        column: x => x.addressee_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_connections_users_ended_by",
                        column: x => x.ended_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_connections_users_requester_id",
                        column: x => x.requester_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "couples",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user1_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user2_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_public = table.Column<bool>(type: "boolean", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ended_by = table.Column<Guid>(type: "uuid", nullable: true),
                    end_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_couples", x => x.id);
                    table.CheckConstraint("ck_couples_not_self", "user1_id <> user2_id");
                    table.CheckConstraint("ck_couples_requested_by", "requested_by IN (user1_id, user2_id)");
                    table.ForeignKey(
                        name: "fk_couples_users_ended_by",
                        column: x => x.ended_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_couples_users_requested_by",
                        column: x => x.requested_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_couples_users_user1_id",
                        column: x => x.user1_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_couples_users_user2_id",
                        column: x => x.user2_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "follows",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    follower_id = table.Column<Guid>(type: "uuid", nullable: false),
                    following_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    following_shop_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_follows", x => x.id);
                    table.CheckConstraint("ck_follows_not_self", "following_user_id IS NULL OR following_user_id <> follower_id");
                    table.CheckConstraint("ck_follows_one_target", "num_nonnulls(following_user_id, following_shop_id) = 1");
                    table.ForeignKey(
                        name: "fk_follows_shops_following_shop_id",
                        column: x => x.following_shop_id,
                        principalTable: "shops",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_follows_users_follower_id",
                        column: x => x.follower_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_follows_users_following_user_id",
                        column: x => x.following_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "matches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user1_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user2_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    unmatched_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matches", x => x.id);
                    table.CheckConstraint("ck_matches_user_order", "user1_id < user2_id");
                    table.ForeignKey(
                        name: "fk_matches_users_user1_id",
                        column: x => x.user1_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_matches_users_user2_id",
                        column: x => x.user2_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "swipes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    to_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_swipes", x => x.id);
                    table.CheckConstraint("ck_swipes_not_self", "from_user_id <> to_user_id");
                    table.ForeignKey(
                        name: "fk_swipes_users_from_user_id",
                        column: x => x.from_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_swipes_users_to_user_id",
                        column: x => x.to_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_blocks_blocked_id",
                table: "blocks",
                column: "blocked_id");

            migrationBuilder.CreateIndex(
                name: "ix_connections_addressee_id_status",
                table: "connections",
                columns: new[] { "addressee_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_connections_ended_by",
                table: "connections",
                column: "ended_by");

            migrationBuilder.CreateIndex(
                name: "ix_connections_requester_id_status",
                table: "connections",
                columns: new[] { "requester_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_couples_ended_by",
                table: "couples",
                column: "ended_by");

            migrationBuilder.CreateIndex(
                name: "ix_couples_requested_by",
                table: "couples",
                column: "requested_by");

            migrationBuilder.CreateIndex(
                name: "ix_couples_user1_id_status",
                table: "couples",
                columns: new[] { "user1_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_couples_user2_id_status",
                table: "couples",
                columns: new[] { "user2_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_follows_follower_id_following_shop_id",
                table: "follows",
                columns: new[] { "follower_id", "following_shop_id" },
                unique: true,
                filter: "following_shop_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_follows_follower_id_following_user_id",
                table: "follows",
                columns: new[] { "follower_id", "following_user_id" },
                unique: true,
                filter: "following_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_follows_following_shop_id",
                table: "follows",
                column: "following_shop_id");

            migrationBuilder.CreateIndex(
                name: "ix_follows_following_user_id",
                table: "follows",
                column: "following_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_matches_user1_id_user2_id",
                table: "matches",
                columns: new[] { "user1_id", "user2_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_matches_user2_id",
                table: "matches",
                column: "user2_id");

            migrationBuilder.CreateIndex(
                name: "ix_swipes_from_user_id_to_user_id",
                table: "swipes",
                columns: new[] { "from_user_id", "to_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_swipes_to_user_id",
                table: "swipes",
                column: "to_user_id");

            // Viết tay: ràng buộc theo cặp không phân biệt thứ tự người, EF không mô tả được.

            // BR-MAT-13: mỗi cặp chỉ có một lời mời Couple đang chờ, ai mời ai cũng vậy.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_couples_pending_pair
                    ON couples (LEAST(user1_id, user2_id), GREATEST(user1_id, user2_id))
                    WHERE status = 'pending';
                """);

            // Bàn giao (quyết định "Kết nối"), BR-MAT-07: mỗi cặp tối đa một dòng pending hoặc accepted.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_connections_open_pair
                    ON connections (LEAST(requester_id, addressee_id), GREATEST(requester_id, addressee_id))
                    WHERE status IN ('pending', 'accepted');
                """);

            // BR-MAT-12 và Bàn giao (quyết định "Couple"): mỗi người tối đa một Couple active.
            // Trigger khóa dòng users của hai người (theo thứ tự id để không deadlock) rồi mới kiểm tra,
            // nên hai lời mời được chấp nhận cùng lúc chạy tuần tự: bên chấp nhận sau nhận lỗi unique_violation
            // với tên ràng buộc uq_couples_one_active_per_user và thao tác lại.
            migrationBuilder.Sql("""
                CREATE FUNCTION couples_one_active_per_user() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.status = 'active' AND (TG_OP = 'INSERT' OR OLD.status IS DISTINCT FROM 'active') THEN
                        PERFORM 1 FROM users
                        WHERE id IN (NEW.user1_id, NEW.user2_id)
                        ORDER BY id
                        FOR NO KEY UPDATE;

                        IF EXISTS (
                            SELECT 1 FROM couples c
                            WHERE c.status = 'active'
                              AND c.id <> NEW.id
                              AND (c.user1_id IN (NEW.user1_id, NEW.user2_id) OR c.user2_id IN (NEW.user1_id, NEW.user2_id))
                        ) THEN
                            RAISE EXCEPTION 'Mỗi người tối đa một Couple active (BR-MAT-12)'
                                USING ERRCODE = 'unique_violation', CONSTRAINT = 'uq_couples_one_active_per_user';
                        END IF;
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER couples_one_active_per_user
                    BEFORE INSERT OR UPDATE OF status ON couples
                    FOR EACH ROW EXECUTE FUNCTION couples_one_active_per_user();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS couples_one_active_per_user ON couples;
                DROP FUNCTION IF EXISTS couples_one_active_per_user();
                DROP INDEX IF EXISTS ux_connections_open_pair;
                DROP INDEX IF EXISTS ux_couples_pending_pair;
                """);

            migrationBuilder.DropTable(
                name: "blocks");

            migrationBuilder.DropTable(
                name: "connections");

            migrationBuilder.DropTable(
                name: "couples");

            migrationBuilder.DropTable(
                name: "follows");

            migrationBuilder.DropTable(
                name: "matches");

            migrationBuilder.DropTable(
                name: "swipes");
        }
    }
}
