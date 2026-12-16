using System.Text.Json;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Api.Administration;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EuroleagueQuiz.Tests;

[Collection("DuelCatalog")]
public sealed class DuelAuditTests
{
    [Fact]
    public async Task Retrying_creation_records_one_invitation()
    {
        var f = new DuelServiceTests.Fixture(); var command = new CreateDuelRequest(Guid.NewGuid(), "Easy");
        await f.Service.CreateAsync(f.Host, command, default); await f.Service.CreateAsync(f.Host, command, default);
        var audit = Assert.Single(f.Repo.Audits); Assert.Equal("Duel.Created", audit.Action);
        Assert.Equal(command.CommandId.ToString(), audit.EntityId); Assert.Equal(f.Host, audit.ActorUserId);
    }

    [Fact]
    public async Task Invitation_ready_and_countdown_do_not_count_as_started()
    {
        var f = new DuelServiceTests.Fixture(); var room = await Countdown(f);
        Assert.Empty(f.Repo.Audits.Where(a => a.Action == "Duel.Started"));
        f.Clock.Advance(3); await f.Service.TickAsync(room.Id, default); await f.Service.TickAsync(room.Id, default);
        var started = Assert.Single(f.Repo.Audits.Where(a => a.Action == "Duel.Started"));
        Assert.Equal("DuelMatch", started.EntityType); Assert.Equal(room.MatchId.ToString(), started.EntityId);
        Assert.Equal("System", started.ActorType);
        using var details = JsonDocument.Parse(started.DetailsJson!);
        Assert.Equal(f.Host, details.RootElement.GetProperty("hostId").GetGuid());
        Assert.False(details.RootElement.GetProperty("isRematch").GetBoolean());
        Assert.False(details.RootElement.TryGetProperty("inviteToken", out _));
    }

    [Fact]
    public async Task First_answer_on_countdown_deadline_does_not_overwrite_start_audit()
    {
        var f = new DuelServiceTests.Fixture(); var room = await Countdown(f); f.Clock.Advance(3);
        var answer = new DuelCommand(Guid.NewGuid(), "answer", Turn: 1, Cell: 0, PlayerId: 1, MatchId: room.MatchId);
        var result = await f.Service.CommandAsync(room.TurnUserId!.Value, room.Id, answer, default);
        await f.Service.CommandAsync(room.TurnUserId.Value, room.Id, answer, default);
        Assert.Equal(2, result.Turn); Assert.Single(f.Repo.Audits.Where(a => a.Action == "Duel.Started"));
    }

    [Fact]
    public async Task Each_rematch_adds_one_new_start_and_one_rematch_start()
    {
        var f = new DuelServiceTests.Fixture(); var room = await f.Start();
        await f.Service.CommandAsync(f.Host, room.Id, new(Guid.NewGuid(), "surrender", MatchId: room.MatchId), default);
        await f.Service.CommandAsync(f.Host, room.Id, new(Guid.NewGuid(), "rematch", MatchId: room.MatchId), default);
        var next = await f.Service.CommandAsync(f.Guest, room.Id, new(Guid.NewGuid(), "rematch", MatchId: room.MatchId), default);
        Assert.Single(f.Repo.Audits.Where(a => a.Action == "Duel.Started"));
        f.Clock.Advance(3); await f.Service.TickAsync(room.Id, default); await f.Service.TickAsync(room.Id, default);
        var starts = f.Repo.Audits.Where(a => a.Action == "Duel.Started").ToArray();
        Assert.Equal(2, starts.Length); Assert.Equal(2, starts.Select(a => a.EntityId).Distinct().Count());
        Assert.Equal(next.MatchId.ToString(), Assert.Single(f.Repo.Audits.Where(a => a.Action == "Duel.RematchStarted")).EntityId);
    }

    [Fact]
    public async Task Reconnects_and_resumes_do_not_add_starts()
    {
        var f = new DuelServiceTests.Fixture(); var room = await f.Start();
        await f.Service.PresenceAsync(f.Host, room.Id, "host", false, default);
        f.Clock.Advance(5); await f.Service.PresenceAsync(f.Host, room.Id, "host", true, default);
        await f.Service.TickAsync(room.Id, default); await f.Service.GetAsync(f.Host, room.Id, default);
        Assert.Single(f.Repo.Audits.Where(a => a.Action == "Duel.Started"));
    }

    [Fact]
    public async Task Interrupted_countdown_has_no_started_event()
    {
        var f = new DuelServiceTests.Fixture(); var room = await Countdown(f);
        f.Live.InstanceId = "restarted"; f.Clock.Advance(3); await f.Service.TickAsync(room.Id, default);
        Assert.Empty(f.Repo.Audits.Where(a => a.Action == "Duel.Started"));
    }

    private static async Task<DuelView> Countdown(DuelServiceTests.Fixture f)
    {
        var room = await f.Create(); await f.Join(room, f.Guest); await f.Approve(room);
        await f.Service.PresenceAsync(f.Host, room.Id, "host", true, default);
        await f.Service.PresenceAsync(f.Guest, room.Id, "guest", true, default);
        await f.Service.CommandAsync(f.Host, room.Id, new(Guid.NewGuid(), "ready"), default);
        return await f.Service.CommandAsync(f.Guest, room.Id, new(Guid.NewGuid(), "ready"), default);
    }
}

public sealed class DuelActivityQueryTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
    private static AuditLog Audit(string action, string type, string? id, DateTime? time = null, string result = "Success") =>
        new(time ?? Now, null, "System", action, result, type, id, null, null);

    [Fact]
    public void Starts_deduplicate_matches_and_exclude_legacy_and_failed_events()
    {
        AuditLog[] logs = [Audit("Duel.Started", "DuelMatch", "one"), Audit("Duel.Started", "DuelMatch", "one"),
            Audit("Duel.Started", "DuelMatch", "two"), Audit("Duel.RematchStarted", "DuelMatch", "two"),
            Audit("Duel.Started", "DuelRoom", "legacy"), Audit("Duel.Started", "DuelMatch", "failed", result: "Failed"),
            Audit("Duel.Started", "DuelMatch", null), Audit("Duel.Ready", "DuelMatch", "ready")];
        Assert.Equal(2, DuelActivityQueries.Starts(logs.AsQueryable()).Count());
        Assert.Single(DuelActivityQueries.Rematches(logs.AsQueryable()));
    }

    [Fact]
    public void Date_filters_use_first_start_not_later_duplicate_and_today_has_exclusive_end()
    {
        AuditLog[] logs = [Audit("Duel.Started", "DuelMatch", "old", Now.AddDays(-1)),
            Audit("Duel.Started", "DuelMatch", "old", Now), Audit("Duel.Started", "DuelMatch", "today", Now),
            Audit("Duel.Started", "DuelMatch", "tomorrow", Now.Date.AddDays(1))];
        var starts = DuelActivityQueries.Starts(logs.AsQueryable());
        Assert.Equal("today", Assert.Single(starts.Where(a => a.StartedAtUtc >= Now.Date && a.StartedAtUtc < Now.Date.AddDays(1))).EntityId);
        Assert.Equal("today", Assert.Single(DuelActivityQueries.InPeriod(starts, Now, Now)).EntityId);
    }

    [Fact]
    public void Invitations_count_each_room_once()
    {
        var logs = new[] { Audit("Duel.Created", "DuelRoom", "room"), Audit("Duel.Created", "DuelRoom", "room"),
            Audit("Duel.Started", "DuelMatch", "first"), Audit("Duel.Started", "DuelMatch", "second") }.AsQueryable();
        Assert.Single(DuelActivityQueries.Invitations(logs));
    }

    [Fact]
    public void Postgres_translates_first_start_date_filter_and_aggregation()
    {
        using var db = Context();
        var sql = DuelActivityQueries.InPeriod(DuelActivityQueries.Starts(db.AuditLogs), Now.Date, Now).ToQueryString();
        Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("min(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DuelMatch", sql);
    }

    [Fact]
    public async Task Reversed_report_dates_are_rejected_without_database_access()
    {
        using var db = Context();
        await Assert.ThrowsAsync<ArgumentException>(() => new AdminAuditLogService(db).GetDuelActivityAsync(Now, Now.AddDays(-1), default));
    }
    private static EuroleagueDbContext Context() => new(new DbContextOptionsBuilder<EuroleagueDbContext>()
        .UseNpgsql("Host=localhost;Database=translation_only;Username=test;Password=test").Options);
}
