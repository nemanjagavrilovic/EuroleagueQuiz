using System.Text.Json;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Domain.Repositories;
namespace EuroleagueQuiz.Tests;
[Collection("DuelCatalog")]
public sealed class DuelServiceTests
{
    [Fact] public async Task Create_retry_recovers_same_invite_and_room() { var f = new Fixture(); var command = new CreateDuelRequest(Guid.NewGuid(), "Normal"); var a = await f.Service.CreateAsync(f.Host, command, default); var b = await f.Service.CreateAsync(f.Host, command, default); Assert.Equal(a.InviteToken, b.InviteToken); Assert.Single(f.Repo.Rooms); }
    [Fact] public async Task Host_must_approve_and_forwarded_invite_cannot_replace_opponent() { var f = new Fixture(); var room = await f.Create(); await f.Join(room, f.Guest); Assert.Null((await f.Service.GetAsync(f.Host, room.Id, default)).OpponentId); await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.CommandAsync(f.Guest, room.Id, new(Guid.NewGuid(), "approve", CandidateId: f.Guest), default)); await f.Approve(room); var outsider = Guid.NewGuid(); f.Repo.Users.Add(outsider); await f.Join(room, outsider); Assert.Equal(f.Guest, (await f.Service.GetAsync(f.Host, room.Id, default)).OpponentId); await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.GetAsync(outsider, room.Id, default)); }
    [Fact] public async Task Invalid_invitation_and_unregistered_identity_are_rejected() { var f = new Fixture(); var r = await f.Create(); await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.CommandAsync(f.Guest, r.Id, new(Guid.NewGuid(), "join", InviteToken: "wrong"), default)); await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.CreateAsync(Guid.NewGuid(), new(Guid.NewGuid(), "Normal"), default)); }
    [Theory]
    [InlineData("Easy")]
    [InlineData("Normal")]
    [InlineData("Hard")]
    [InlineData("Legend")]
    public async Task All_levels_have_two_distinct_answers_and_no_answers_in_public_snapshot(string level) { var f = new Fixture(); var r = await f.Start(level); var state = f.State(r.Id); Assert.All(state.Match!.Answers, c => Assert.True(c.Keys.Distinct().Count() >= 2)); var json = JsonSerializer.Serialize(r); Assert.DoesNotContain("Answers", json); Assert.DoesNotContain("Moves", json); Assert.Equal(9, r.Cells.Count); }
    [Fact] public async Task Duplicate_and_concurrent_move_retries_claim_only_one_cell() { var f = new Fixture(); var r = await f.Start(); var request = new DuelCommand(Guid.NewGuid(), "answer", r.Turn, 0, 1, MatchId: r.MatchId); var views = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => f.Service.CommandAsync(r.TurnUserId!.Value, r.Id, request, default))); Assert.All(views, v => Assert.Equal(views[0].Revision, v.Revision)); Assert.Single(f.State(r.Id).Match!.Moves); Assert.Single(views[0].Cells.Where(c => c.Sign != null)); var mismatch = request with { Cell = 1 }; await Assert.ThrowsAsync<ArgumentException>(() => f.Service.CommandAsync(r.TurnUserId!.Value, r.Id, mismatch, default)); }
    [Fact] public async Task Command_from_other_match_and_nonexistent_player_does_not_consume_turn() { var f = new Fixture(); var r = await f.Start(); var response = await f.Service.CommandAsync(r.TurnUserId!.Value, r.Id, new(Guid.NewGuid(), "answer", r.Turn, 0, 1, MatchId: Guid.NewGuid()), default); Assert.Equal(r.Turn, response.Turn); response = await f.Service.CommandAsync(r.TurnUserId.Value, r.Id, new(Guid.NewGuid(), "answer", r.Turn, 0, 999, MatchId: r.MatchId), default); Assert.Equal(r.Turn, response.Turn); }
    [Fact] public async Task Multiple_connections_do_not_pause_until_last_tab_leaves() { var f = new Fixture(); var r = await f.Start(); await f.Service.PresenceAsync(f.Host, r.Id, "second", true, default); r = await f.Service.PresenceAsync(f.Host, r.Id, "host", false, default); Assert.Equal("Playing", r.Phase); r = await f.Service.PresenceAsync(f.Host, r.Id, "second", false, default); Assert.Equal("Paused", r.Phase); }
    [Fact] public async Task Restart_interrupts_without_recording_loss_and_rematch_swaps_signs() { var f = new Fixture(); var r = await f.Start(); var oldX = r.Players.Single(p => p.Sign == "X").Id; f.Live.InstanceId = "new-process"; await f.Service.TickAsync(r.Id, default); r = await f.Service.GetAsync(f.Host, r.Id, default); Assert.Equal("Interrupted", r.Phase); Assert.Null(r.WinnerId); Assert.Equal("Interrupted", Assert.Single(f.Repo.Results).Outcome); await f.Service.CommandAsync(f.Host, r.Id, new(Guid.NewGuid(), "rematch", MatchId: r.MatchId), default); r = await f.Service.CommandAsync(f.Guest, r.Id, new(Guid.NewGuid(), "rematch", MatchId: r.MatchId), default); Assert.Equal("Countdown", r.Phase); Assert.Equal("O", r.Players.Single(p => p.Id == oldX).Sign); Assert.NotEqual(r.MatchId, f.Repo.Results[0].Id); }
    [Fact] public async Task Worker_finishes_timeout_without_browser_request() { var f = new Fixture(); var r = await f.Start(); for (var i = 0; i < 5; i++) { f.Clock.Advance(30); await f.Service.TickAsync(r.Id, default); } Assert.Equal("Inactivity", Assert.Single(f.Repo.Results).Outcome); }
    [Theory]
    [InlineData(GridDifficulty.Easy)]
    [InlineData(GridDifficulty.Normal)]
    [InlineData(GridDifficulty.Hard)]
    [InlineData(GridDifficulty.Legend)]
    public async Task Singleton_only_catalog_is_rejected_by_duels_but_solo_generator_is_unchanged(GridDifficulty level)
    {
        var f = new Fixture(); f.Catalog.PlayerCount = 1; var generator = new GridService(f.Catalog, f.Catalog);
        var solo = await generator.CreateGridAsync(default, difficulty: level); Assert.Equal(3, solo.RowTeams.Count);
        await Assert.ThrowsAsync<InvalidOperationException>(() => generator.CreateDuelGridAsync(default, level, []));
    }
    [Fact]
    public async Task Fresh_snapshots_do_not_take_a_room_transaction_lock()
    {
        var f = new Fixture(); var room = await f.Create(); var locks = f.Repo.LockCalls;
        await f.Service.GetAsync(f.Host, room.Id, default);
        Assert.Equal(locks, f.Repo.LockCalls);
    }
    [Fact]
    public async Task Match_generation_and_rematch_do_not_query_nine_intersections()
    {
        var f = new Fixture(); var r = await f.Start(); Assert.Equal(0, f.Catalog.PairQueries);
        await f.Service.CommandAsync(f.Host, r.Id, new(Guid.NewGuid(), "surrender", MatchId: r.MatchId), default);
        await f.Service.CommandAsync(f.Host, r.Id, new(Guid.NewGuid(), "rematch", MatchId: r.MatchId), default);
        r = await f.Service.CommandAsync(f.Guest, r.Id, new(Guid.NewGuid(), "rematch", MatchId: r.MatchId), default);
        Assert.Equal("Countdown", r.Phase); Assert.Equal(0, f.Catalog.PairQueries);
    }
    [Fact]
    public async Task Opponent_can_decline_and_receive_a_new_rematch_request()
    {
        var f = new Fixture(); var r = await f.Start();
        await f.Service.CommandAsync(f.Host, r.Id, new(Guid.NewGuid(), "surrender", MatchId: r.MatchId), default);
        await f.Service.CommandAsync(f.Host, r.Id, new(Guid.NewGuid(), "rematch", MatchId: r.MatchId), default);
        r = await f.Service.CommandAsync(f.Guest, r.Id, new(Guid.NewGuid(), "decline-rematch", MatchId: r.MatchId), default);
        Assert.All(r.Players, p => Assert.False(p.Rematch)); Assert.Equal(f.Guest, r.RematchDeclinedBy);
        r = await f.Service.CommandAsync(f.Host, r.Id, new(Guid.NewGuid(), "rematch", MatchId: r.MatchId), default);
        Assert.Null(r.RematchDeclinedBy); Assert.True(r.Players.Single(p => p.Id == f.Host).Rematch);
        Assert.Single(f.Repo.Results);
    }
    internal sealed class Fixture
    {
        public Guid Host = Guid.NewGuid(), Guest = Guid.NewGuid(); public MemoryRepo Repo = new(); public Clock Clock = new(); public Live Live = new(); public Catalog Catalog = new(); public DuelService Service;
        public Fixture() { Repo.Users.UnionWith([Host, Guest]); typeof(GridService).GetField("Catalog", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.SetValue(null, null); Service = new(Repo, new GridService(Catalog, Catalog), Live, Clock, Catalog); }
        public Task<DuelView> Create(string level = "Normal") => Service.CreateAsync(Host, new(Guid.NewGuid(), level), default);
        public Task<DuelView> Join(DuelView r, Guid user) => Service.CommandAsync(user, r.Id, new(Guid.NewGuid(), "join", InviteToken: r.InviteToken), default);
        public Task<DuelView> Approve(DuelView r) => Service.CommandAsync(Host, r.Id, new(Guid.NewGuid(), "approve", CandidateId: Guest), default);
        public DuelState State(Guid id) => JsonSerializer.Deserialize<DuelState>(Repo.Rooms[id].StateJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        public async Task<DuelView> Start(string level = "Normal") { var r = await Create(level); await Join(r, Guest); await Approve(r); await Service.PresenceAsync(Host, r.Id, "host", true, default); await Service.PresenceAsync(Guest, r.Id, "guest", true, default); await Service.CommandAsync(Host, r.Id, new(Guid.NewGuid(), "ready"), default); await Service.CommandAsync(Guest, r.Id, new(Guid.NewGuid(), "ready"), default); Clock.Advance(3); await Service.TickAsync(r.Id, default); return await Service.GetAsync(Host, r.Id, default); }
    }
    internal sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; public void Advance(int seconds) => Now = Now.AddSeconds(seconds); }
    internal sealed class Live : IDuelLive
    {
        public bool IsHealthy => true; public string InstanceId { get; set; } = "process"; private readonly HashSet<(Guid, Guid, string)> connections = [];
        public bool Connected(Guid r, Guid u) => connections.Any(p => p.Item1 == r && p.Item2 == u); public void Connect(Guid r, Guid u, string c) => connections.Add((r, u, c)); public void Disconnect(Guid r, Guid u, string c) => connections.Remove((r, u, c));
        public Task ChangedAsync(Guid r, CancellationToken ct) => Task.CompletedTask; public Task AuditAsync(Guid r, Guid? a, string action, object? details, CancellationToken ct) => Task.CompletedTask;
    }
    internal sealed class MemoryRepo : IDuelRepository
    {
        public int LockCalls { get; private set; }
        public List<AuditLog> Audits = [];
        public void Add(AuditLog auditLog) => Audits.Add(auditLog);
        private readonly SemaphoreSlim gate = new(1); public Dictionary<Guid, DuelRoom> Rooms = []; public HashSet<Guid> Users = []; public List<DuelMatchResult> Results = []; private readonly List<DuelCommandReceipt> receipts = [];
        public async Task<T> LockedAsync<T>(Guid id, Func<Task<T>> action, CancellationToken ct) { LockCalls++; await gate.WaitAsync(ct); try { return await action(); } finally { gate.Release(); } }
        public Task<DuelRoom?> FindAsync(Guid id, CancellationToken ct) => Task.FromResult(Rooms.GetValueOrDefault(id)); public void Add(DuelRoom room) => Rooms.Add(room.Id, room);
        public Task<string?> ActiveNameAsync(Guid id, CancellationToken ct) => Task.FromResult<string?>(Users.Contains(id) ? "Demo player" : null);
        public Task<DuelCommandReceipt?> ReceiptAsync(Guid r, Guid a, Guid c, CancellationToken ct) => Task.FromResult(receipts.SingleOrDefault(x => x.RoomId == r && x.ActorId == a && x.CommandId == c)); public void Add(DuelCommandReceipt receipt) => receipts.Add(receipt); public void Add(DuelMatchResult result) => Results.Add(result);
        public Task<IReadOnlyList<Guid>> DueAsync(DateTime now, string instance, CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>>([]);
        public Task<IReadOnlyList<DuelMatchResult>> HistoryAsync(Guid user, int page, CancellationToken ct) => Task.FromResult<IReadOnlyList<DuelMatchResult>>(Results);
        public Task<DuelHistoryPage> HistoryPageAsync(Guid user, int page, CancellationToken ct) => Task.FromResult(new DuelHistoryPage([], page, 10, Results.Count));
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }
    internal sealed class Catalog : ITeamRepository, IPlayerTeamSeasonRepository, IPlayerRepository
    {
        public int PlayerCount { get; set; } = 2;
        public int PairQueries { get; private set; }
        private readonly Team[] teams = Enumerable.Range(1, 7).Select(i => Set(new Team(i.ToString(), "Club " + i), "Id", (long)i)).ToArray();
        private readonly Player[] players = [Set(new Player("1", "Alex Player"), "Id", 1L), Set(new Player("2", "Jamie Player"), "Id", 2L)];
        private static T Set<T>(T value, string name, object id) { typeof(T).GetProperty(name)!.SetValue(value, id); return value; }
        private IReadOnlyList<PlayerTeamSeason> All() => players.Take(PlayerCount).SelectMany(p => teams.Select(t => { var rel = new PlayerTeamSeason(p, t, new Season("2025", "2025", 2025, 2026), "test"); Set(rel, "PlayerId", p.Id); Set(rel, "TeamId", t.Id); return rel; })).ToArray();
        Task<IReadOnlyList<Team>> ITeamRepository.GetAllAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<Team>>(teams);
        Task<IReadOnlyList<PlayerTeamSeason>> IPlayerTeamSeasonRepository.GetAllAsync(CancellationToken ct) => Task.FromResult(All());
        public Task<IReadOnlyList<PlayerTeamSeason>> GetPlayersForTeamsAsync(long a, long b, CancellationToken ct) { PairQueries++; return Task.FromResult<IReadOnlyList<PlayerTeamSeason>>(All().Where(p => p.TeamId == a).ToArray()); }
        Task<Player?> IPlayerRepository.GetByIdAsync(long id, CancellationToken ct) => Task.FromResult(players.SingleOrDefault(p => p.Id == id));
        Task<Team?> ITeamRepository.GetByIdAsync(long id, CancellationToken ct) => throw new NotSupportedException(); Task<Team?> ITeamRepository.GetByExternalIdAsync(string id, CancellationToken ct) => throw new NotSupportedException(); Task ITeamRepository.AddAsync(Team t, CancellationToken ct) => throw new NotSupportedException();
        Task<Player?> IPlayerRepository.GetByExternalIdAsync(string id, CancellationToken ct) => throw new NotSupportedException(); Task<IReadOnlyList<Player>> IPlayerRepository.GetAllAsync(CancellationToken ct) => throw new NotSupportedException(); Task<IReadOnlyList<Player>> IPlayerRepository.SearchAsync(string t, int l, CancellationToken ct) => throw new NotSupportedException(); Task IPlayerRepository.AddAsync(Player p, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PlayerTeamSeason>> GetForPlayerAsync(long id, CancellationToken ct) => throw new NotSupportedException(); public Task<IReadOnlyList<long>> GetTeamIdsWithAtLeastPlayersAsync(int m, CancellationToken ct) => throw new NotSupportedException(); public Task<PlayerTeamSeason?> FindForPlayerAndTeamAsync(long p, long t, CancellationToken ct) => throw new NotSupportedException(); public Task<IReadOnlyList<PlayerTeamSeason>> GetForTeamAsync(long t, CancellationToken ct) => throw new NotSupportedException(); public Task<PlayerTeamSeason?> FindAsync(long p, long t, long s, CancellationToken ct) => throw new NotSupportedException(); public Task AddAsync(PlayerTeamSeason p, CancellationToken ct) => throw new NotSupportedException();
    }
}
