using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EuroleagueQuiz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GridDuels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DuelRooms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HostId = table.Column<Guid>(type: "uuid", nullable: false),
                    OpponentId = table.Column<Guid>(type: "uuid", nullable: true),
                    InviteHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StateJson = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    NextActionAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    InstanceId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DuelRooms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DuelRooms_AspNetUsers_HostId",
                        column: x => x.HostId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DuelRooms_AspNetUsers_OpponentId",
                        column: x => x.OpponentId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DuelCommandReceipts",
                columns: table => new
                {
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommandId = table.Column<Guid>(type: "uuid", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ResponseJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DuelCommandReceipts", x => new { x.RoomId, x.ActorId, x.CommandId });
                    table.ForeignKey(
                        name: "FK_DuelCommandReceipts_DuelRooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "DuelRooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DuelMatchResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    HostId = table.Column<Guid>(type: "uuid", nullable: false),
                    OpponentId = table.Column<Guid>(type: "uuid", nullable: false),
                    WinnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Difficulty = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FinishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DuelMatchResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DuelMatchResults_DuelRooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "DuelRooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DuelMatchResults_HostId_FinishedAtUtc",
                table: "DuelMatchResults",
                columns: new[] { "HostId", "FinishedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DuelMatchResults_OpponentId_FinishedAtUtc",
                table: "DuelMatchResults",
                columns: new[] { "OpponentId", "FinishedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DuelMatchResults_RoomId",
                table: "DuelMatchResults",
                column: "RoomId");

            migrationBuilder.CreateIndex(
                name: "IX_DuelRooms_HostId",
                table: "DuelRooms",
                column: "HostId");

            migrationBuilder.CreateIndex(
                name: "IX_DuelRooms_NextActionAtUtc",
                table: "DuelRooms",
                column: "NextActionAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_DuelRooms_OpponentId",
                table: "DuelRooms",
                column: "OpponentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DuelCommandReceipts");

            migrationBuilder.DropTable(
                name: "DuelMatchResults");

            migrationBuilder.DropTable(
                name: "DuelRooms");
        }
    }
}
