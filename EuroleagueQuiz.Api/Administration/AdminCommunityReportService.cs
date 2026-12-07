using System.Globalization;
using EuroleagueQuiz.Domain.Auditing;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EuroleagueQuiz.Api.Administration;

public sealed record CommunityReportDay(DateOnly Date, int GameRuns);
public sealed record CommunityReportGame(string Game, string Name, int GameRuns, decimal Share);
public sealed record CommunityReportAudience(int RegisteredGameStarts, int GuestGameStarts)
{
    public int TotalGameStarts => RegisteredGameStarts + GuestGameStarts;
    public decimal RegisteredShare => TotalGameStarts == 0 ? 0 : Math.Round(100m * RegisteredGameStarts / TotalGameStarts, 1);
    public decimal GuestShare => TotalGameStarts == 0 ? 0 : Math.Round(100m * GuestGameStarts / TotalGameStarts, 1);
}
public sealed record AdminCommunityReport(DateOnly FromDate, DateOnly ToDate, DateTime GeneratedAtUtc,
    string PeriodLabel, int TotalGameRuns, int NewVerifiedAccounts, int GuestIdentities, int GameModes,
    IReadOnlyList<CommunityReportDay> Daily, IReadOnlyList<CommunityReportGame> Games,
    IReadOnlyList<string> MostPlayed, IReadOnlyList<string> Notes, string PostText, CommunityReportAudience Audience);
internal sealed record CommunityCount(DateOnly Date, string Game, int Count);
internal sealed class PracticeReportRun
{
    public string Action { get; init; } = "";
    public DateTime StartedAtUtc { get; init; }
}

internal static class CommunityReportWindow
{
    internal static readonly DateOnly TrackingStartedOn = new(2026, 11, 18);

    internal static DateOnly StartDate(DateOnly today, int days)
    {
        if (days is not (7 or 30 or 90)) throw new ArgumentException("Choose a 7-, 30- or 90-day reporting period.");
        var requested = today.AddDays(1 - days);
        // Preserve a valid window even if a development clock is set before tracking began.
        var earliest = today < TrackingStartedOn ? today : TrackingStartedOn;
        return requested < earliest ? earliest : requested;
    }
}

internal static class CommunityReportQueries
{
    internal static IQueryable<PracticeReportRun> RegisteredDailyStarts(IQueryable<AuditLog> logs)
    {
        var actions = GameAuditCatalog.Games.SelectMany(game => new[] {
            GameAuditCatalog.Action(game.Game, "ranked", false), GameAuditCatalog.Action(game.Game, "daily", false)
        }).ToArray();
        return logs.Where(x => x.ActorType == "User" && x.ActorUserId != null && x.EntityId != null
                && (x.EntityType == "DailyGridChallenge" || x.EntityType == "DailyGameChallenge") && actions.Contains(x.Action))
            .GroupBy(x => new { x.ActorUserId, x.Action, x.EntityType, x.EntityId })
            .Select(group => new PracticeReportRun { Action = group.Key.Action, StartedAtUtc = group.Min(x => x.OccurredAtUtc) });
    }

    internal static IQueryable<PracticeReportRun> GuestStarts(IQueryable<AuditLog> logs)
    {
        var actions = GuestGameAudit.Games.Select(x => x.StartedAction).ToArray();
        return GuestActivityQueries.Tracked(logs).Where(x => actions.Contains(x.Action))
            .GroupBy(x => new { x.Action, x.EntityId })
            .Select(group => new PracticeReportRun { Action = group.Key.Action, StartedAtUtc = group.Min(x => x.OccurredAtUtc) });
    }

    internal static IQueryable<PracticeReportRun> PracticeRuns(IQueryable<AuditLog> logs)
    {
        var actions = GameAuditCatalog.Games.Select(x => GameAuditCatalog.Action(x.Game, "practice", false)).ToArray();
        // Aggregate before date filtering: retry duplicates cannot move an older run into a new period.
        return logs.Where(x => x.ActorType == "User" && x.ActorUserId != null && x.EntityId != null
                && x.EntityType == "PracticeGameSession" && actions.Contains(x.Action))
            .GroupBy(x => new { x.ActorUserId, x.Action, x.EntityId })
            .Select(group => new PracticeReportRun { Action = group.Key.Action, StartedAtUtc = group.Min(x => x.OccurredAtUtc) });
    }
}

internal static class CommunityReportBuilder
{
    internal static AdminCommunityReport Build(DateOnly from, DateOnly to, DateTime generated,
        IReadOnlyList<CommunityCount> counts, int accounts, int guests, DateTime? guestTracking, DateTime? practiceTracking, CommunityReportAudience? audience = null)
    {
        audience ??= new(0, 0);
        var catalog = GameAuditCatalog.Games;
        var known = catalog.Select(x => x.Game).ToHashSet();
        var rows = counts.Where(x => x.Date >= from && x.Date <= to && known.Contains(x.Game)).ToList();
        var total = rows.Sum(x => x.Count);
        var games = catalog.Select(game => {
            var count = rows.Where(x => x.Game == game.Game).Sum(x => x.Count);
            return new CommunityReportGame(game.Game, game.Name, count, total == 0 ? 0 : Math.Round(100m * count / total,1));
        }).OrderByDescending(x => x.GameRuns).ThenBy(x => x.Name, StringComparer.Ordinal).ToList();
        var daily = Enumerable.Range(0,to.DayNumber-from.DayNumber+1).Select(i => {
            var date = from.AddDays(i);return new CommunityReportDay(date,rows.Where(x => x.Date == date).Sum(x => x.Count));
        }).ToList();
        var top = total == 0 ? [] : games.Where(x => x.GameRuns == games[0].GameRuns).Select(x => x.Name).ToArray();
        var culture = CultureInfo.InvariantCulture;
        var label = $"{from.ToString("d MMM yyyy",culture)} – {to.ToString("d MMM yyyy",culture)}";
        var notes = new List<string> {
            "All dates use UTC. Today's figures are partial and reflect the time of report generation.",
            "Audit collection began on 18 November 2026. Reporting windows are shortened when necessary to exclude earlier dates; the displayed period applies to all report metrics and exports.",
            "Game runs = saved daily Grid/game attempts plus deduplicated registered practice-start events. Each Grid level counts as a separate run. Starts and completions are never added together.",
            "Daily attempt IDs are counted once, including guest attempts later claimed by an account. Practice runs are deduplicated by account, game action and session ID using their first recorded start.",
            "Audited game starts by player type is a separate audit-only measure: registered daily/ranked starts and registered practice starts versus guest starts. Each account/action/session or challenge and each guest attempt key is counted once, using its first start before filtering dates. Completion events, guesses and resumes are not added.",
            "The audience split describes start events, not unique attempts or people. A guest attempt claimed by an account can produce a start in each category. Its total can differ from saved game runs. Older completion-only activity is not inferred as a start; missing or removed audit history cannot be backfilled.",
            "New verified accounts = currently email-confirmed, non-deleted, non-admin accounts created in the reporting period. Account status reflects report generation time; this is not a historical account-status snapshot.",
            "Registered gameplay excludes currently deleted accounts and admin accounts. Historical activity attributed to deleted accounts may therefore be absent.",
            "Guest identities are distinct browser/app IDs with audited gameplay activity. They are not unique people and must not be added to account counts. Someone can play as a guest and later register.",
            "The report does not claim a successfully-solved rate: completed games can include revealed answers. Countries and returning-player rates are not inferred.",
            "Test traffic and bots are not automatically identifiable. Use a clean production reporting period for public posts. No emails, names, tokens or user identifiers are exported."
        };
        void Coverage(string label, DateTime? first)
        {
            if (first is null) notes.Add($"{label}: no audit tracking data is available.");
            else if (DateOnly.FromDateTime(first.Value) > from) notes.Add($"{label} begins {first.Value.ToString("yyyy-MM-dd HH:mm",culture)} UTC; the reporting period includes time before tracking began.");
        }
        Coverage("Guest identity tracking",guestTracking);Coverage("Practice-start tracking",practiceTracking);
        var insight = top.Length == 0 ? "No game runs were recorded in this reporting window."
            : top.Length == 1 ? $"The most-played game was {top[0]}, with {games[0].Share.ToString("0.#",culture)}% of recorded game runs."
            : $"The most-played games were {string.Join(", ",top)} — tied at {games[0].GameRuns.ToString("N0",culture)} recorded runs each.";
        var coverageIncomplete = guestTracking is null || practiceTracking is null
            || DateOnly.FromDateTime(guestTracking.Value) > from || DateOnly.FromDateTime(practiceTracking.Value) > from;
        var post = $"I turned my interest in EuroLeague basketball into Pick & Roll.\n\nCommunity snapshot: {label} (UTC).\n\n" +
            $"• {total.ToString("N0",culture)} recorded game runs\n• {accounts.ToString("N0",culture)} new verified player accounts\n• {guests.ToString("N0",culture)} guest browser/app identities with gameplay activity\n\n" +
            $"Audited game starts: {audience.RegisteredGameStarts.ToString("N0",culture)} from registered players ({audience.RegisteredShare.ToString("0.#",culture)}%) and {audience.GuestGameStarts.ToString("N0",culture)} from guests ({audience.GuestShare.ToString("0.#",culture)}%). This is an audit-start measure, separate from saved game runs; a guest-to-account handover can appear in both categories.\n\n" +
            insight + $"\n\nThere are {catalog.Count} quiz games to try, from Player Grid to Higher or Lower. Built with Angular, .NET and PostgreSQL.\n\n" +
            (coverageIncomplete ? "Guest/practice figures cover the available tracking period; earlier activity is not backfilled.\n\n" : "") +
            "EuroLeague fans: which game would you try first?\n\nPlay at https://pickandroll.io/\n\n#EuroLeague #Basketball #BuildInPublic #WebDevelopment";
        return new(from,to,generated,label,total,accounts,guests,catalog.Count,daily,games,top,notes,post,audience);
    }
}

public sealed class AdminCommunityReportService(EuroleagueDbContext db, TimeProvider clock)
{
    public async Task<AdminCommunityReport> GetAsync(int days,CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var to = DateOnly.FromDateTime(now);var from = CommunityReportWindow.StartDate(to,days);
        var start = from.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc);
        var until = to.AddDays(1).ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc);
        var admins = from link in db.UserRoles join role in db.Roles on link.RoleId equals role.Id
                     where role.NormalizedName == "ADMIN" select link.UserId;
        var players = db.Users.Where(x => !x.IsDeleted && !admins.Contains(x.Id)).Select(x => x.Id);
        var counts = await db.DailyGridAttempts.AsNoTracking()
            .Where(x => x.Date >= from && x.Date <= to && (x.UserId == null || players.Contains(x.UserId.Value)))
            .GroupBy(x => x.Date).Select(group => new CommunityCount(group.Key,"grid",group.Count())).ToListAsync(ct);
        var knownGames = GameAuditCatalog.Games.Select(x => x.Game).ToArray();
        counts.AddRange(await db.DailyGameAttempts.AsNoTracking()
            .Where(x => x.Date >= from && x.Date <= to && knownGames.Contains(x.Game) && (x.UserId == null || players.Contains(x.UserId.Value)))
            .GroupBy(x => new {x.Date,x.Game}).Select(group => new CommunityCount(group.Key.Date,group.Key.Game,group.Count())).ToListAsync(ct));
        var practice = CommunityReportQueries.PracticeRuns(db.AuditLogs.AsNoTracking().Where(x => x.ActorUserId.HasValue && players.Contains(x.ActorUserId.Value)));
        var practiceCounts = await practice.Where(x => x.StartedAtUtc >= start && x.StartedAtUtc < until)
            .GroupBy(x => new { Date = x.StartedAtUtc.Date, x.Action })
            .Select(group => new { group.Key.Date,group.Key.Action,Count=group.Count() }).ToListAsync(ct);
        var byAction = GameAuditCatalog.Games.ToDictionary(x=>GameAuditCatalog.Action(x.Game,"practice",false),x=>x.Game);
        counts.AddRange(practiceCounts.Select(x=>new CommunityCount(DateOnly.FromDateTime(x.Date),byAction[x.Action],x.Count)));
        var accounts = await db.Users.CountAsync(x=>!x.IsDeleted && x.EmailConfirmed && !admins.Contains(x.Id) && x.CreatedAtUtc >= start && x.CreatedAtUtc < until,ct);
        var trackedGuests = GuestActivityQueries.Tracked(db.AuditLogs.AsNoTracking());
        var guests = await GuestActivityQueries.UniqueGuestIds(trackedGuests.Where(x=>x.OccurredAtUtc >= start && x.OccurredAtUtc < until)).CountAsync(ct);
        var firstGuest = await trackedGuests.Select(x=>(DateTime?)x.OccurredAtUtc).MinAsync(ct);
        var firstPractice = await practice.Select(x=>(DateTime?)x.StartedAtUtc).MinAsync(ct);
        var registeredDaily = CommunityReportQueries.RegisteredDailyStarts(db.AuditLogs.AsNoTracking()
            .Where(x => x.ActorUserId.HasValue && players.Contains(x.ActorUserId.Value)));
        var registeredStarts = await registeredDaily.CountAsync(x => x.StartedAtUtc >= start && x.StartedAtUtc < until, ct)
            + practiceCounts.Sum(x => x.Count);
        var guestStarts = await CommunityReportQueries.GuestStarts(db.AuditLogs.AsNoTracking())
            .CountAsync(x => x.StartedAtUtc >= start && x.StartedAtUtc < until, ct);
        return CommunityReportBuilder.Build(from,to,now,counts,accounts,guests,firstGuest,firstPractice,
            new CommunityReportAudience(registeredStarts,guestStarts));
    }
}
