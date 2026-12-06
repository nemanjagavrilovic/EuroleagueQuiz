using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Application.Services;

public sealed record HigherLowerDefinition(HigherLowerQuestion Question, decimal ActualValue, int? Attempts);
public static class HigherLowerRules
{
    public const string Game = "higher-lower";
    public static readonly DateOnly RankedFromDate = new(2026, 12, 4);
    public static int LastCompletedSeason(DateTime utc) => utc.Month >= 7 ? utc.Year - 1 : utc.Year - 2;
    public static IReadOnlyList<HigherLowerDefinition> Generate(IReadOnlyList<PlayerSeasonStatistics> rows, int season, Random random)
    {
        var definitions = new List<HigherLowerDefinition>();
        var candidates = rows.Where(x => x.GamesPlayed >= 10).OrderBy(_ => random.Next()).ToList();
        foreach (var player in candidates)
        {
            var metrics = new List<(string Name, string Unit, decimal Value, int? Attempts)>
            {
                ("Points per game", "", (decimal)player.Points / player.GamesPlayed, null),
                ("Assists per game", "", (decimal)player.Assists / player.GamesPlayed, null),
                ("Rebounds per game", "", (decimal)player.Rebounds / player.GamesPlayed, null)
            };
            if (player.FreeThrowsAttempted >= 30) metrics.Add(("Free-throw percentage", "%", player.FreeThrowsMade * 100m / player.FreeThrowsAttempted, player.FreeThrowsAttempted));
            if (player.TwoPointsAttempted >= 50) metrics.Add(("Two-point percentage", "%", player.TwoPointsMade * 100m / player.TwoPointsAttempted, player.TwoPointsAttempted));
            if (player.ThreePointsAttempted >= 30) metrics.Add(("Three-point percentage", "%", player.ThreePointsMade * 100m / player.ThreePointsAttempted, player.ThreePointsAttempted));
            // Five higher and five lower answers, shuffled after generation.
            var higher = definitions.Count % 2 == 0;
            var choices = metrics.Select(m =>
            {
                var value = decimal.Round(m.Value, 1, MidpointRounding.AwayFromZero);
                var distance = m.Unit == "%" ? random.Next(2,9) : random.Next(1,5) * .5m;
                var threshold = m.Unit == "%" ? decimal.Round(value,0) + (higher ? -distance : distance)
                    : decimal.Floor(value * 2) / 2 + (higher ? -distance : distance);
                return (m, value, threshold);
            }).Where(x => x.threshold > 0 && (x.m.Unit != "%" || x.threshold < 100) &&
                (higher ? x.value > x.threshold : x.value < x.threshold)).OrderBy(_ => random.Next()).ToList();
            if (choices.Count == 0) continue;
            var choice = choices[0];
            definitions.Add(new(new(player.PlayerName, player.PlayerExternalId, $"{season}–{(season + 1)%100:00}",
                choice.m.Name, choice.m.Unit, choice.threshold, player.GamesPlayed), choice.value, choice.m.Attempts));
            if (definitions.Count == 10) break;
        }
        if (definitions.Count != 10) throw new InvalidOperationException($"Import statistics for {season}–{season+1} with at least ten eligible players first.");
        return definitions.OrderBy(_ => random.Next()).ToList();
    }
    public static void Apply(HigherLowerState state, IReadOnlyList<HigherLowerDefinition> questions, HigherLowerCommand request)
    {
        if (request.CommandId == Guid.Empty) throw new ArgumentException("A command ID is required.");
        if (state.Commands.Contains(request.CommandId)) return;
        if (state.Completed) return;
        if (request.QuestionNumber != state.Index + 1) throw new ArgumentException("This question changed. Reload saved progress.");
        if (request.Action == "bank")
        {
            if (state.PointsAtRisk == 0) throw new ArgumentException("Earn points before banking them.");
            state.Score = state.PointsAtRisk; state.Completed = true;
        }
        else if (request.Action == "next")
        {
            if (!state.Answered) throw new ArgumentException("Answer the current question first.");
            state.Index++; state.Answered = false;
        }
        else if (request.Action is "higher" or "lower")
        {
            if (state.Answered) throw new ArgumentException("This question is already answered.");
            var definition = questions[state.Index];
            var correct = (definition.ActualValue > definition.Question.Threshold) == (request.Action == "higher");
            state.PointsAtRisk = correct ? state.PointsAtRisk + 10 : 0;
            state.LastResult = new(state.Index + 1, correct, definition.ActualValue, definition.Question.Threshold,
                definition.Question.Statistic, definition.Question.Unit, definition.Attempts);
            state.Answered = true;
            if (state.Index == 9) { state.Score = state.PointsAtRisk; state.Completed = true; }
        }
        else throw new ArgumentException("Choose higher, lower, next or bank.");
        state.Commands.Add(request.CommandId);
    }
}
public sealed class HigherLowerState
{
    public int Index { get; set; }
    public int PointsAtRisk { get; set; }
    public int Score { get; set; }
    public bool Answered { get; set; }
    public bool Completed { get; set; }
    public HigherLowerResult? LastResult { get; set; }
    public HashSet<Guid> Commands { get; set; } = [];
}
