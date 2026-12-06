using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EuroleagueQuiz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayerSeasonStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlayerSeasonStatistics",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SeasonStartYear = table.Column<int>(type: "integer", nullable: false),
                    PlayerExternalId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PlayerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    GamesPlayed = table.Column<int>(type: "integer", nullable: false),
                    Points = table.Column<int>(type: "integer", nullable: false),
                    Assists = table.Column<int>(type: "integer", nullable: false),
                    Rebounds = table.Column<int>(type: "integer", nullable: false),
                    FreeThrowsMade = table.Column<int>(type: "integer", nullable: false),
                    FreeThrowsAttempted = table.Column<int>(type: "integer", nullable: false),
                    TwoPointsMade = table.Column<int>(type: "integer", nullable: false),
                    TwoPointsAttempted = table.Column<int>(type: "integer", nullable: false),
                    ThreePointsMade = table.Column<int>(type: "integer", nullable: false),
                    ThreePointsAttempted = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerSeasonStatistics", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerSeasonStatistics_SeasonStartYear_PlayerExternalId",
                table: "PlayerSeasonStatistics",
                columns: new[] { "SeasonStartYear", "PlayerExternalId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlayerSeasonStatistics");
        }
    }
}
