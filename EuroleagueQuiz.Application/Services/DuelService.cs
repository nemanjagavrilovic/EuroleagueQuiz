using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Domain.Repositories;
namespace EuroleagueQuiz.Application.Services;

public sealed class DuelService(IDuelRepository repo, GridService grids,
    IDuelLive live, TimeProvider clock, IPlayerRepository players)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static DuelState Read(DuelRoom room) => JsonSerializer.Deserialize<DuelState>(room.StateJson, Json)!;

    public async Task<DuelView> CreateAsync(Guid actor, CreateDuelRequest request, CancellationToken ct)
    {
        if (!live.IsHealthy) throw new InvalidOperationException("Duels are temporarily unavailable.");
        if (request.CommandId == Guid.Empty || !Enum.TryParse<GridDifficulty>(request.Difficulty, true, out var difficulty) || !Enum.IsDefined(difficulty))
            throw new ArgumentException("Choose Easy, Normal, Hard or Legend.");
        var name = await repo.ActiveNameAsync(actor, ct) ?? throw new UnauthorizedAccessException();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var response = await repo.LockedAsync(request.CommandId, async () =>
        {
            var existing = await repo.FindAsync(request.CommandId, ct);
            if (existing != null)
            {
                if (existing.HostId != actor) throw new UnauthorizedAccessException();
                var receipt = await repo.ReceiptAsync(existing.Id, actor, request.CommandId, ct);
                if (receipt == null || receipt.Fingerprint != Hash("create:" + difficulty)) throw new ArgumentException("Use a new command ID for another room.");
                return JsonSerializer.Deserialize<DuelView>(receipt.ResponseJson, Json)!;
            }
            var now = Now;
            var room = new DuelRoom
            {
                Id = request.CommandId,
                HostId = actor,
                InviteHash = Hash(token),
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(10),
                NextActionAtUtc = now.AddMinutes(10),
                InstanceId = live.InstanceId
            };
            var state = new DuelState { Difficulty = difficulty.ToString(), Names = { [actor] = name }, Revision = 1 };
            room.StateJson = JsonSerializer.Serialize(state, Json); repo.Add(room);
            var created = View(room, state, actor, "Invite a friend.") with { InviteToken = token };
            repo.Add(new DuelCommandReceipt
            {
                RoomId = room.Id,
                ActorId = actor,
                CommandId = request.CommandId,
                Fingerprint = Hash("create:" + difficulty),
                ResponseJson = JsonSerializer.Serialize(created, Json)
            });
            repo.Add(new AuditLog(now, actor, "User", "Duel.Created", "Success", "DuelRoom", room.Id.ToString(),
                null, JsonSerializer.Serialize(new { difficulty = difficulty.ToString() }, Json)));
            await repo.SaveAsync(ct); return created;
        }, ct);
        return response;
    }
    public async Task<DuelView> GetAsync(Guid actor, Guid id, CancellationToken ct)
    {
        // A fresh snapshot needs no transaction/advisory lock. Commands remain
        // serialized, and overdue snapshots still execute the authoritative tick.
        if (await repo.ActiveNameAsync(actor, ct) == null) throw new UnauthorizedAccessException();
        var room = await repo.FindAsync(id, ct) ?? throw new KeyNotFoundException("Duel not found.");
        var state = Read(room);
        if (actor != room.HostId && actor != room.OpponentId && !state.Candidates.ContainsKey(actor)) throw new UnauthorizedAccessException();
        if (room.InstanceId == live.InstanceId && (room.NextActionAtUtc == null || room.NextActionAtUtc > Now))
            return View(room, state, actor, null);
        return await RunAsync(id, actor, null, null, ct);
    }
    public async Task<DuelView> CommandAsync(Guid actor, Guid id, DuelCommand command, CancellationToken ct)
    {
        if (command.CommandId == Guid.Empty) throw new ArgumentException("A command ID is required.");
        return await RunAsync(id, actor, command, null, ct);
    }
    public async Task<DuelView> PresenceAsync(Guid actor, Guid id, string connection, bool connected, CancellationToken ct) =>
        await RunAsync(id, actor, null, (connection, connected), ct);
    public async Task TickAsync(Guid id, CancellationToken ct) => await RunAsync(id, null, null, null, ct);
    public Task<IReadOnlyList<DuelMatchResult>> HistoryAsync(Guid actor, int page, CancellationToken ct) => repo.HistoryAsync(actor, page, ct);

    public Task<DuelHistoryPage> HistoryPageAsync(Guid actor, int page, CancellationToken ct) => repo.HistoryPageAsync(actor, page, ct);

    private async Task<DuelView> RunAsync(Guid id, Guid? actor, DuelCommand? command, (string Id, bool Connected)? presence, CancellationToken ct)
    {
        var changed = false; string? auditAction = null; object? auditDetails = null;
        var response = await repo.LockedAsync(id, async () =>
        {
            var room = await repo.FindAsync(id, ct) ?? throw new KeyNotFoundException("Duel not found.");
            var state = Read(room);
            string? name = null;
            if (actor.HasValue)
            {
                name = presence is { Connected: false } ? state.Names.GetValueOrDefault(actor.Value) : await repo.ActiveNameAsync(actor.Value, ct) ?? throw new UnauthorizedAccessException();
                if (command?.Action != "join" && actor != room.HostId && actor != room.OpponentId && !state.Candidates.ContainsKey(actor.Value))
                    throw new UnauthorizedAccessException();
            }
            if (command?.Action == "join" && actor != room.HostId && actor != room.OpponentId &&
                (command.InviteToken == null || !CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(Hash(command.InviteToken)), Encoding.ASCII.GetBytes(room.InviteHash))))
                throw new UnauthorizedAccessException();
            var fingerprint = command == null ? null : Hash(JsonSerializer.Serialize(command, Json));
            if (command != null)
            {
                var receipt = await repo.ReceiptAsync(id, actor!.Value, command.CommandId, ct);
                if (receipt != null)
                {
                    if (receipt.Fingerprint != fingerprint) throw new ArgumentException("This command ID was already used for another action.");
                    return JsonSerializer.Deserialize<DuelView>(receipt.ResponseJson, Json)!;
                }
            }
            var wasTerminal = DuelRules.Terminal(state); var previousMatchId = state.Match?.Id;
            // A process restart cannot be charged as a player's disconnect/timeout.
            if (room.InstanceId != live.InstanceId)
            {
                if (state.Match != null && !wasTerminal) DuelRules.Finish(state, "Interrupted", null);
                room.InstanceId = live.InstanceId; changed = true;
            }
            var phaseBeforeTick = state.Phase; var movesBeforeTick = state.Match?.Moves.Count ?? 0;
            changed |= DuelRules.Tick(state, room.ExpiresAtUtc, Now);
            if ((state.Match?.Moves.Count ?? 0) > movesBeforeTick) auditAction = "TurnTimedOut";
            if (phaseBeforeTick == "Countdown" && state.Phase == "Playing")
            {
                // Save in the room transaction, independently of a simultaneous
                // answer/presence event. Receipt retries cannot duplicate a start.
                var started = state.Match!;
                var details = JsonSerializer.Serialize(new { roomId = id, matchId = started.Id,
                    hostId = room.HostId, opponentId = room.OpponentId, difficulty = state.Difficulty,
                    isRematch = state.Boards.Count > 1 }, Json);
                repo.Add(new AuditLog(Now, null, "System", "Duel.Started", "Success", "DuelMatch",
                    started.Id.ToString(), null, details));
                if (state.Boards.Count > 1)
                    repo.Add(new AuditLog(Now, null, "System", "Duel.RematchStarted", "Success", "DuelMatch",
                        started.Id.ToString(), null, details));
            }
            string? message = null;
            if (presence.HasValue && actor.HasValue)
            {
                if (presence.Value.Connected) live.Connect(id, actor.Value, presence.Value.Id);
                else live.Disconnect(id, actor.Value, presence.Value.Id);
                var oldPhase = state.Phase;
                changed |= DuelRules.Presence(state, actor.Value, live.Connected(id, actor.Value), Now);
                if (state.Phase != oldPhase) auditAction = state.Phase == "Paused" ? "Paused" : "Resumed";
                changed = true; // Lobby presence also needs to reach the other participant.
            }
            if (command != null)
            {
                var user = actor!.Value;
                try
                {
                    if (command.Action is "answer" or "surrender" or "rematch" or "decline-rematch" or "offer-draw" or "accept-draw" or "decline-draw")
                        if (command.MatchId == null || command.MatchId != state.Match?.Id)
                            throw new ArgumentException("This action belongs to another match. Refresh the board.");
                    switch (command.Action)
                    {
                        case "join":
                            if (user == room.HostId || user == room.OpponentId) break;
                            if (state.Phase != "Lobby" || room.OpponentId != null || Now >= room.ExpiresAtUtc)
                                throw new ArgumentException("This invitation is closed.");
                            if (command.InviteToken == null || !CryptographicOperations.FixedTimeEquals(
                                Encoding.ASCII.GetBytes(Hash(command.InviteToken)), Encoding.ASCII.GetBytes(room.InviteHash)))
                                throw new UnauthorizedAccessException();
                            if (state.Candidates.Count >= 20 && !state.Candidates.ContainsKey(user)) throw new ArgumentException("The lobby is full.");
                            state.Candidates[user] = name!; message = "Waiting for the host to approve you."; break;
                        case "approve":
                            if (user != room.HostId) throw new UnauthorizedAccessException();
                            if (state.Phase != "Lobby" || room.OpponentId != null || !command.CandidateId.HasValue || Now >= room.ExpiresAtUtc)
                                throw new ArgumentException("That request is no longer available.");
                            var candidate = command.CandidateId.Value;
                            if (!state.Candidates.ContainsKey(candidate)) throw new ArgumentException("Candidate not found.");
                            var candidateName = await repo.ActiveNameAsync(candidate, ct) ?? throw new ArgumentException("That account is unavailable.");
                            room.OpponentId = candidate; state.Names[candidate] = candidateName; state.Candidates.Clear(); break;
                        case "ready":
                        case "rematch":
                            Member(room, user);
                            if (room.OpponentId == null) throw new ArgumentException("Wait for your opponent.");
                            var rematch = command.Action == "rematch";
                            if (rematch ? state.Phase is not ("Finished" or "Interrupted") : state.Phase != "Lobby")
                                throw new ArgumentException("This action is no longer available.");
                            if (!live.Connected(id, user)) throw new ArgumentException("Reconnect to the duel first.");
                            var ready = rematch ? state.Rematch : state.Ready; ready.Add(user);
                            if (rematch) state.RematchDeclinedBy = null;
                            if (ready.Count == 2)
                            {
                                if (!live.Connected(id, room.HostId) || !live.Connected(id, room.OpponentId.Value))
                                    throw new ArgumentException("Both players must be connected.");
                                await StartAsync(room, state, rematch, ct);
                            }
                            break;
                        case "decline-rematch":
                            Member(room, user);
                            if (state.Phase is not ("Finished" or "Interrupted")) throw new ArgumentException("This request is no longer available.");
                            state.Rematch.Clear(); state.RematchDeclinedBy = user;
                            message = "Rematch request declined."; break;
                        case "offer-draw":
                            Member(room, user);
                            if (!live.Connected(id, user) || room.OpponentId is null ||
                                !live.Connected(id, user == room.HostId ? room.OpponentId.Value : room.HostId))
                                throw new ArgumentException("Both players must be connected to offer a draw.");
                            DuelRules.OfferDraw(state, user, command.CommandId, command.Turn);
                            RecordDrawAudit(room, state.Match!.Id, user, "DrawOffered", command.CommandId, user);
                            message = "Draw offer sent. The turn timer keeps running."; break;
                        case "accept-draw":
                        case "decline-draw":
                            Member(room, user);
                            if (!live.Connected(id, user)) throw new ArgumentException("Reconnect to the duel first.");
                            var offeredBy = state.Match?.DrawOfferedBy;
                            DuelRules.RespondToDraw(state, user, command.DrawOfferId, command.Action == "accept-draw");
                            RecordDrawAudit(room, state.Match!.Id, user, command.Action == "accept-draw" ? "DrawAccepted" : "DrawDeclined", command.DrawOfferId!.Value, offeredBy);
                            message = command.Action == "accept-draw" ? "Draw agreed. No winner or loser." : "Draw declined. Keep playing.";
                            break;
                        case "answer":
                            Member(room, user);
                            if (!live.Connected(id, user)) throw new ArgumentException("Reconnect to the duel first.");
                            if (command.PlayerId <= 0 || (!(state.Match?.Answers.Any(a => a.ContainsKey(command.PlayerId)) ?? false) && await players.GetByIdAsync(command.PlayerId, ct) == null))
                                throw new ArgumentException("Select a player from the suggestions.");
                            message = DuelRules.Answer(state, user, command.Turn, command.Cell, command.PlayerId, Now); break;
                        case "surrender":
                            Member(room, user);
                            if (state.Match == null || DuelRules.Terminal(state)) throw new ArgumentException("There is no active match.");
                            DuelRules.Finish(state, "Surrender", user == state.Match.X ? state.Match.O : state.Match.X); break;
                        default: throw new ArgumentException("Unknown duel action.");
                    }
                    changed = true; auditAction = command.Action switch
                    {
                        "offer-draw" or "accept-draw" or "decline-draw" => null,
                        "join" => "JoinRequested",
                        "approve" => "OpponentApproved",
                        "ready" => "Ready",
                        "answer" => "Answered",
                        "surrender" => "Surrendered",
                        "rematch" => "RematchRequested",
                        "decline-rematch" => "RematchDeclined",
                        _ => command.Action
                    };
                    auditDetails = new { command.Cell, command.PlayerId, MatchId = state.Match?.Id, Turn = state.Match?.Turn, Result = state.Match?.Moves.LastOrDefault()?.Result };
                }
                catch (ArgumentException ex) { message = ex.Message; }
            }
            if (changed)
            {
                state.Revision++;
                if (!wasTerminal && DuelRules.Terminal(state) && state.Match != null && state.Match.Id == previousMatchId)
                {
                    repo.Add(new DuelMatchResult
                    {
                        Id = state.Match.Id,
                        RoomId = id,
                        HostId = room.HostId,
                        OpponentId = room.OpponentId!.Value,
                        WinnerId = state.Match.WinnerId,
                        Outcome = state.Match.Outcome ?? "Interrupted",
                        Difficulty = state.Difficulty,
                        FinishedAtUtc = Now
                    });
                    auditAction = "Finished"; auditDetails = new { state.Match.Outcome, state.Match.WinnerId };
                }
                SaveState(room, state);
            }
            var view = View(room, state, actor ?? room.HostId, message);
            if (command != null) repo.Add(new DuelCommandReceipt
            {
                RoomId = id,
                ActorId = actor!.Value,
                CommandId = command.CommandId,
                Fingerprint = fingerprint!,
                ResponseJson = JsonSerializer.Serialize(view, Json)
            });
            await repo.SaveAsync(ct); return view;
        }, ct);
        if (changed) await live.ChangedAsync(id, ct);
        if (auditAction != null) await live.AuditAsync(id, actor, auditAction, auditDetails, ct);
        return response;
    }
    private void RecordDrawAudit(DuelRoom room, Guid matchId, Guid actor, string action, Guid offerId, Guid? offeredBy)
    {
        repo.Add(new AuditLog(Now, actor, "User", "Duel." + action, "Success", "DuelMatch", matchId.ToString(), null,
            JsonSerializer.Serialize(new { roomId = room.Id, matchId, offerId, offeredBy }, Json)));
    }

    private static void Member(DuelRoom room, Guid actor)
    {
        if (actor != room.HostId && actor != room.OpponentId) throw new UnauthorizedAccessException();
    }
    private async Task StartAsync(DuelRoom room, DuelState state, bool rematch, CancellationToken ct)
    {
        if (!live.IsHealthy) throw new ArgumentException("Duels are temporarily unavailable. Please try again shortly.");
        DuelBoardDefinition board;
        try { board = await grids.CreateDuelBoardAsync(ct, Enum.Parse<GridDifficulty>(state.Difficulty), state.Boards.TakeLast(10).ToArray()); }
        catch (InvalidOperationException) { throw new ArgumentException("A new valid board could not be generated. Import more player data, then try again."); }
        var grid = board.Grid; var answers = board.Answers;
        if (answers.Count != 9 || answers.Any(cell => cell.Count < 2)) throw new ArgumentException("Not enough player data for a valid duel.");
        if (!rematch && Now.AddSeconds(3) >= room.ExpiresAtUtc) throw new ArgumentException("The invitation has expired.");
        var x = rematch ? state.Match!.O : (RandomNumberGenerator.GetInt32(2) == 0 ? room.HostId : room.OpponentId!.Value);
        var o = x == room.HostId ? room.OpponentId!.Value : room.HostId;
        state.Match = new DuelMatchState { X = x, O = o, Active = x, Grid = grid, Answers = answers, DeadlineUtc = Now.AddSeconds(3) };
        state.Phase = "Countdown"; state.Ready.Clear(); state.Rematch.Clear(); state.RematchDeclinedBy = null; state.Boards.Add(grid);
        if (state.Boards.Count > 10) state.Boards.RemoveAt(0);
    }
    private void SaveState(DuelRoom room, DuelState state)
    {
        room.StateJson = JsonSerializer.Serialize(state, Json);
        room.NextActionAtUtc = state.Phase == "Lobby" ? room.ExpiresAtUtc : state.Match?.DeadlineUtc;
        if (state.Phase == "Paused") room.NextActionAtUtc = state.Match!.AbsentSince.Min(p => p.Value.AddSeconds(30 - state.Match.RecoveryUsed.GetValueOrDefault(p.Key)));
        if (DuelRules.Terminal(state)) room.NextActionAtUtc = null;
    }
    private DuelView View(DuelRoom room, DuelState state, Guid viewer, string? message)
    {
        var m = state.Match; var member = viewer == room.HostId || viewer == room.OpponentId; var now = Now;
        DuelPerson Person(Guid id, string name) => new(id, name, m == null ? "" : id == m.X ? "X" : "O", live.Connected(room.Id, id),
            state.Ready.Contains(id), state.Rematch.Contains(id), m?.Timeouts.GetValueOrDefault(id) ?? 0,
            Math.Max(0, 30 - (m?.RecoveryUsed.GetValueOrDefault(id) ?? 0) - (m?.AbsentSince.TryGetValue(id, out var absent) == true ? (now - absent).TotalSeconds : 0)));
        var players = state.Names.Select(p => Person(p.Key, p.Value)).ToArray();
        var candidates = viewer == room.HostId ? state.Candidates.Select(p => Person(p.Key, p.Value)).ToArray() : Array.Empty<DuelPerson>();
        return new(room.Id, state.Revision, state.Difficulty, state.Phase, now, room.ExpiresAtUtc, room.HostId, room.OpponentId,
            players, candidates, member ? m?.Grid : null, member ? m?.Cells ?? [] : [], member ? m?.Id : null, member ? m?.Active : null,
            m?.Turn ?? 0, member ? m?.DeadlineUtc : null, m?.DeadlineUtc is DateTime deadline ? Math.Max(0, (deadline - now).TotalSeconds) : m?.RemainingSeconds ?? 0,
            m?.WinnerId, m?.Outcome, message)
        {
            RematchDeclinedBy = state.RematchDeclinedBy,
            DrawOfferId = member ? m?.DrawOfferId : null, DrawOfferedBy = member ? m?.DrawOfferedBy : null,
            DrawDeclinedBy = member ? m?.DrawDeclinedBy : null, LastDrawOfferId = member ? m?.LastDrawOfferIds.GetValueOrDefault(viewer) : null,
            CanOfferDraw = member && DuelRules.CanOfferDraw(state, viewer) && live.Connected(room.Id, viewer) &&
                room.OpponentId.HasValue && live.Connected(room.Id, viewer == room.HostId ? room.OpponentId.Value : room.HostId)
        };
    }
}
