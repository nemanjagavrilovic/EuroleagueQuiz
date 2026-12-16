using EuroleagueQuiz.Domain.Entities;

namespace EuroleagueQuiz.Api.Administration;

public sealed record DuelActivityCount
{
    public string? EntityId { get; init; }
    public DateTime StartedAtUtc { get; init; }
}

public static class DuelActivityQueries
{
    public static IQueryable<DuelActivityCount> Starts(IQueryable<AuditLog> logs) => Events(logs, "Duel.Started", "DuelMatch");
    public static IQueryable<DuelActivityCount> Rematches(IQueryable<AuditLog> logs) => Events(logs, "Duel.RematchStarted", "DuelMatch");
    public static IQueryable<DuelActivityCount> Invitations(IQueryable<AuditLog> logs) => Events(logs, "Duel.Created", "DuelRoom");

    // Deduplicate before date filtering, so a repeated event cannot move a match
    // into another day or inflate its count. Legacy room-only Started logs lack
    // a reliable match identity and cannot distinguish multiple rematches.
    private static IQueryable<DuelActivityCount> Events(IQueryable<AuditLog> logs, string action, string type) => logs
        .Where(x => x.Action == action && x.Result == "Success" && x.EntityType == type && x.EntityId != null && x.EntityId != "")
        .GroupBy(x => x.EntityId).Select(g => new DuelActivityCount { EntityId = g.Key, StartedAtUtc = g.Min(x => x.OccurredAtUtc) });

    public static IQueryable<DuelActivityCount> InPeriod(IQueryable<DuelActivityCount> query, DateTime? from, DateTime? to)
    {
        if (from > to) throw new ArgumentException("The start date must be before the end date.");
        if (from.HasValue) query = query.Where(x => x.StartedAtUtc >= from.Value);
        if (to.HasValue) query = query.Where(x => x.StartedAtUtc <= to.Value);
        return query;
    }
}
