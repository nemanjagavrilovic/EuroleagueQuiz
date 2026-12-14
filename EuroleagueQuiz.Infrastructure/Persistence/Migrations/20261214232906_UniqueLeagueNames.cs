using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EuroleagueQuiz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UniqueLeagueNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Fail clearly before schema changes; never silently rename or delete existing leagues.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "Leagues" GROUP BY upper(btrim("Name")) HAVING COUNT(*) > 1) THEN
                        RAISE EXCEPTION 'Duplicate league names exist. Resolve them before applying UniqueLeagueNames. No leagues were renamed or deleted.';
                    END IF;
                END; $$;
                """);
            migrationBuilder.AddColumn<string>(
                name: "NormalizedName",
                table: "Leagues",
                type: "text",
                nullable: false,
                computedColumnSql: "upper(btrim(\"Name\"))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Leagues_NormalizedName",
                table: "Leagues",
                column: "NormalizedName",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Leagues_NormalizedName",
                table: "Leagues");

            migrationBuilder.DropColumn(
                name: "NormalizedName",
                table: "Leagues");
        }
    }
}
