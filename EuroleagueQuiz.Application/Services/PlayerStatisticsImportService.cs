using System.Globalization;
using Microsoft.VisualBasic.FileIO;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Application.Services;

public sealed class PlayerStatisticsImportService(IPlayerStatisticsRepository repository)
{
    public async Task<int> ImportAsync(Stream stream, int season, CancellationToken ct)
    {
        var rows = Parse(stream, season);
        await repository.ReplaceSeasonAsync(season, rows, ct);
        return rows.Count;
    }
    public static IReadOnlyList<PlayerSeasonStatistics> Parse(Stream stream, int season)
    {
        if (season is < 2000 or > 2100) throw new ArgumentException("Invalid season start year.");
        using var reader = new TextFieldParser(stream) { HasFieldsEnclosedInQuotes = true };
        reader.SetDelimiters(",");
        var headers = reader.ReadFields() ?? throw new ArgumentException("CSV is empty.");
        var columns = headers.Select((x,i) => (x,i)).ToDictionary(x => x.x.Trim().TrimStart('\uFEFF'), x => x.i);
        string[] required = ["season_code","player_id","player","team_id","games_played","points","assists","total_rebounds",
            "free_throws_made","free_throws_attempted","two_points_made","two_points_attempted","three_points_made","three_points_attempted"];
        if (required.Any(x => !columns.ContainsKey(x))) throw new ArgumentException("Upload euroleague_players.csv, the player-season summary file.");
        var result = new Dictionary<string, PlayerSeasonStatistics>(StringComparer.Ordinal);
        var seen = new HashSet<string>();
        while (!reader.EndOfData)
        {
            var cells = reader.ReadFields()!;
            if (cells.Length != headers.Length) throw new ArgumentException("A CSV row has an invalid column count.");
            string Get(string key) => cells[columns[key]].Trim();
            if (Get("season_code") != $"E{season}") continue;
            var id = Get("player_id"); var name = Get("player"); var team = Get("team_id");
            if (string.IsNullOrWhiteSpace(id) || id.Length > 100 || string.IsNullOrWhiteSpace(name) || name.Length > 200 || id == team)
                throw new ArgumentException("CSV contains an invalid player identity or a team-total row.");
            if (!seen.Add(id + ":" + team)) throw new ArgumentException("Duplicate player/team/season row in CSV.");
            int Number(string key)
            {
                if (!decimal.TryParse(Get(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ||
                    value < 0 || value > 1000000 || value != decimal.Truncate(value))
                    throw new ArgumentException($"Invalid {key} for player {id}.");
                return (int)value;
            }
            if (!result.TryGetValue(id, out var row))
            {
                var parts = name.Split(',', 2, StringSplitOptions.TrimEntries);
                row = new() { SeasonStartYear = season, PlayerExternalId = id,
                    PlayerName = parts.Length == 2 ? $"{parts[1]} {parts[0]}" : name };
                result.Add(id,row);
            }
            var games = Number("games_played"); var points = Number("points");
            var ftm = Number("free_throws_made"); var fta = Number("free_throws_attempted");
            var twom = Number("two_points_made"); var twoa = Number("two_points_attempted");
            var threem = Number("three_points_made"); var threea = Number("three_points_attempted");
            if (ftm > fta || twom > twoa || threem > threea || points != ftm + 2*twom + 3*threem)
                throw new ArgumentException($"Inconsistent shooting totals for player {id}.");
            row.GamesPlayed += games; row.Points += points; row.Assists += Number("assists"); row.Rebounds += Number("total_rebounds");
            row.FreeThrowsMade += ftm; row.FreeThrowsAttempted += fta;
            row.TwoPointsMade += twom; row.TwoPointsAttempted += twoa;
            row.ThreePointsMade += threem; row.ThreePointsAttempted += threea;
        }
        if (result.Count < 10) throw new ArgumentException("The selected season needs at least ten players. Nothing was imported.");
        return result.Values.ToList();
    }
}
