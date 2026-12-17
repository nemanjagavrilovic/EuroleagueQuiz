using EuroleagueQuiz.Application.DTOs;
namespace EuroleagueQuiz.Application.Services;
public sealed class DuelState
{
    public long Revision { get; set; }
    public string Difficulty { get; set; } = "Normal"; public string Phase { get; set; } = "Lobby";
    public Dictionary<Guid, string> Names { get; set; } = []; public Dictionary<Guid, string> Candidates { get; set; } = [];
    public HashSet<Guid> Ready { get; set; } = []; public HashSet<Guid> Rematch { get; set; } = [];
    public Guid? RematchDeclinedBy { get; set; }
    public List<GridDefinitionDto> Boards { get; set; } = []; public DuelMatchState? Match { get; set; }
}
public sealed class DuelMatchState
{
    public Guid Id { get; set; } = Guid.NewGuid(); public Guid X { get; set; }
    public Guid O { get; set; }
    public Guid Active { get; set; }
    public long Turn { get; set; } = 1; public GridDefinitionDto Grid { get; set; } = null!;
    public List<Dictionary<long, string>> Answers { get; set; } = [];
    public List<DuelCell> Cells { get; set; } = Enumerable.Range(0, 9).Select(i => new DuelCell(i, null, null)).ToList();
    public Dictionary<Guid, int> Timeouts { get; set; } = []; public Dictionary<Guid, double> RecoveryUsed { get; set; } = [];
    public Dictionary<Guid, DateTime> AbsentSince { get; set; } = [];
    public DateTime? DeadlineUtc { get; set; }
    public double RemainingSeconds { get; set; } = 30; public bool Started { get; set; }
    public Guid? WinnerId { get; set; }
    public string? Outcome { get; set; }
    public Guid? DrawOfferId { get; set; }
    public Guid? DrawOfferedBy { get; set; }
    public Guid? DrawDeclinedBy { get; set; }
    public Dictionary<Guid, long> LastDrawOfferTurns { get; set; } = [];
    public Dictionary<Guid, Guid> LastDrawOfferIds { get; set; } = [];
    public List<DuelMove> Moves { get; set; } = [];
}
public sealed record DuelMove(long Turn, Guid ActorId, int Cell, long? PlayerId, string Result, DateTime AtUtc);
// Time is supplied by the server; clients cannot decide deadlines or outcomes.
public static class DuelRules
{
    private static readonly int[][] Lines = [[0, 1, 2], [3, 4, 5], [6, 7, 8], [0, 3, 6], [1, 4, 7], [2, 5, 8], [0, 4, 8], [2, 4, 6]];
    public static bool Terminal(DuelState s) => s.Phase is "Finished" or "Interrupted" or "Expired";
    public static void Finish(DuelState s, string outcome, Guid? winner)
    {
        s.Phase = outcome == "Interrupted" ? "Interrupted" : "Finished"; s.Match!.WinnerId = winner; s.Match.Outcome = outcome; s.Match.DeadlineUtc = null; s.Match.DrawOfferId = null; s.Match.DrawOfferedBy = null;
    }
    public static bool CanOfferDraw(DuelState s, Guid actor) => s.Phase == "Playing" && s.Match is { } m &&
        (actor == m.X || actor == m.O) && m.DrawOfferId is null && m.LastDrawOfferTurns.GetValueOrDefault(actor) != m.Turn;
    public static void OfferDraw(DuelState s, Guid actor, Guid offerId, long turn)
    {
        if (!CanOfferDraw(s, actor) || s.Match!.Turn != turn || offerId == Guid.Empty)
            throw new ArgumentException("A draw offer is not available for this turn.");
        var m = s.Match; m.DrawOfferId = offerId; m.DrawOfferedBy = actor; m.DrawDeclinedBy = null;
        m.LastDrawOfferTurns[actor] = turn; m.LastDrawOfferIds[actor] = offerId;
    }
    public static void RespondToDraw(DuelState s, Guid actor, Guid? offerId, bool accept)
    {
        var m = s.Match;
        if (s.Phase != "Playing" || m is null || (actor != m.X && actor != m.O) || m.DrawOfferedBy == actor ||
            m.DrawOfferId is null || offerId != m.DrawOfferId)
            throw new ArgumentException("This draw offer is no longer available.");
        if (accept) Finish(s, "Draw", null);
        else { m.DrawOfferId = null; m.DrawOfferedBy = null; m.DrawDeclinedBy = actor; }
    }

    public static void Advance(DuelState s, DateTime now)
    {
        var m = s.Match!; m.Active = m.Active == m.X ? m.O : m.X; m.Turn++; m.RemainingSeconds = 30; m.DeadlineUtc = now.AddSeconds(30);
    }
    public static string Answer(DuelState s, Guid actor, long turn, int cell, long playerId, DateTime now)
    {
        var m = s.Match ?? throw new ArgumentException("The match has not started.");
        if (s.Phase != "Playing" || m.Active != actor || m.Turn != turn || m.DeadlineUtc <= now) throw new ArgumentException("This turn is no longer available. Refresh the board.");
        if (cell < 0 || cell > 8 || m.Cells[cell].Sign != null || playerId <= 0) throw new ArgumentException("Choose an empty cell and a player.");
        m.Timeouts[actor] = 0; var correct = m.Answers[cell].TryGetValue(playerId, out var name);
        m.Moves.Add(new(m.Turn, actor, cell, playerId, correct ? "Correct" : "Wrong", now));
        if (correct)
        {
            var sign = actor == m.X ? "X" : "O"; m.Cells[cell] = new(cell, sign, name);
            if (Lines.Any(line => line.All(i => m.Cells[i].Sign == sign))) Finish(s, "Win", actor);
            else if (m.Cells.All(c => c.Sign != null)) Finish(s, "Draw", null);
        }
        if (!Terminal(s)) Advance(s, now); return correct ? "Cell claimed." : "That player does not connect these clubs. Turn passed.";
    }
    public static bool Tick(DuelState s, DateTime expires, DateTime now)
    {
        var m = s.Match;
        if (s.Phase == "Lobby" || (m?.Started != true && s.Boards.Count == 1 && !Terminal(s)))
        {
            if (now >= expires) { s.Phase = "Expired"; return true; }
        }
        if (m == null || Terminal(s)) return false;
        if (s.Phase == "Paused")
        {
            if (m.AbsentSince.Any(p => (now - p.Value).TotalSeconds + m.RecoveryUsed.GetValueOrDefault(p.Key) >= 30))
            {
                if (m.AbsentSince.Count == 2) Finish(s, "Interrupted", null);
                else { var absent = m.AbsentSince.Keys.Single(); Finish(s, "Disconnect", absent == m.X ? m.O : m.X); }
                return true;
            }
            return false;
        }
        if (m.DeadlineUtc > now || m.DeadlineUtc == null) return false;
        if (s.Phase == "Countdown") { s.Phase = "Playing"; m.Started = true; m.DeadlineUtc = now.AddSeconds(30); return true; }
        if (s.Phase != "Playing") return false;
        var actor = m.Active; m.Timeouts[actor] = m.Timeouts.GetValueOrDefault(actor) + 1;
        m.Moves.Add(new(m.Turn, actor, -1, null, "Timeout", now));
        if (m.Timeouts[actor] >= 3) Finish(s, "Inactivity", actor == m.X ? m.O : m.X); else Advance(s, now); return true;
    }
    public static bool Presence(DuelState s, Guid actor, bool connected, DateTime now)
    {
        var m = s.Match; if (m == null || Terminal(s) || (actor != m.X && actor != m.O)) return false;
        if (!connected)
        {
            if (m.AbsentSince.ContainsKey(actor)) return false;
            if (s.Phase is "Playing" or "Countdown") m.RemainingSeconds = Math.Max(0, (m.DeadlineUtc!.Value - now).TotalSeconds);
            m.AbsentSince[actor] = now; m.DeadlineUtc = null; s.Phase = "Paused"; return true;
        }
        if (!m.AbsentSince.Remove(actor, out var start)) return false;
        m.RecoveryUsed[actor] = m.RecoveryUsed.GetValueOrDefault(actor) + (now - start).TotalSeconds;
        if (m.AbsentSince.Count == 0) { s.Phase = m.Started ? "Playing" : "Countdown"; m.DeadlineUtc = now.AddSeconds(m.RemainingSeconds); }
        return true;
    }
}
