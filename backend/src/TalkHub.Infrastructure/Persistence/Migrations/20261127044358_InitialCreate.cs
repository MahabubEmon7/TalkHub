using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TalkHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "guest_users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    guest_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nickname = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_active_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_guest_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rooms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_by_guest_id = table.Column<Guid>(type: "uuid", nullable: false),
                    max_participants = table.Column<int>(type: "integer", nullable: false),
                    room_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    realtime_kit_meeting_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rooms", x => x.id);
                    table.ForeignKey(
                        name: "FK_rooms_guest_users_created_by_guest_id",
                        column: x => x.created_by_guest_id,
                        principalTable: "guest_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "room_participants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_id = table.Column<Guid>(type: "uuid", nullable: false),
                    guest_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    realtime_kit_participant_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    left_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_muted = table.Column<bool>(type: "boolean", nullable: false),
                    connection_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_room_participants", x => x.id);
                    table.ForeignKey(
                        name: "FK_room_participants_guest_users_guest_user_id",
                        column: x => x.guest_user_id,
                        principalTable: "guest_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_room_participants_rooms_room_id",
                        column: x => x.room_id,
                        principalTable: "rooms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_guest_users_guest_id",
                table: "guest_users",
                column: "guest_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_guest_users_last_active_at",
                table: "guest_users",
                column: "last_active_at");

            migrationBuilder.CreateIndex(
                name: "ix_room_participants_active_unique",
                table: "room_participants",
                columns: new[] { "room_id", "guest_user_id" },
                unique: true,
                filter: "left_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_room_participants_guest_user_id",
                table: "room_participants",
                column: "guest_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_room_participants_room_active",
                table: "room_participants",
                columns: new[] { "room_id", "left_at" });

            migrationBuilder.CreateIndex(
                name: "IX_rooms_created_by_guest_id",
                table: "rooms",
                column: "created_by_guest_id");

            migrationBuilder.CreateIndex(
                name: "ix_rooms_discovery",
                table: "rooms",
                columns: new[] { "room_type", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_rooms_room_code",
                table: "rooms",
                column: "room_code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "room_participants");

            migrationBuilder.DropTable(
                name: "rooms");

            migrationBuilder.DropTable(
                name: "guest_users");
        }
    }
}
