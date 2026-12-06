using System.Text.Json;
using System.Security.Cryptography;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Domain.Repositories;
using Microsoft.Extensions.Caching.Memory;
namespace EuroleagueQuiz.Application.Services;

public sealed class HigherLowerPracticeStore : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 5000 });
    public sealed class Session(Guid owner, IReadOnlyList<HigherLowerDefinition> questions)
    {
        public Guid Owner { get; } = owner;
        public IReadOnlyList<HigherLowerDefinition> Questions { get; } = questions;
        public HigherLowerState State { get; } = new();
        public SemaphoreSlim Gate { get; } = new(1);
    }
    public Guid Add(Guid owner, IReadOnlyList<HigherLowerDefinition> questions)
    {
        var id = Guid.NewGuid(); cache.Set(id, new Session(owner, questions), new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24) }); return id;
    }
    public Session Find(Guid id, Guid owner) => cache.TryGetValue(id, out Session? value) && value!.Owner == owner
        ? value : throw new ArgumentException("Practice session expired. Start a new run.");
    public void Dispose() => cache.Dispose();
}
public sealed class HigherLowerService(IDailyGameRepository repository, IPlayerStatisticsRepository statistics,
    HigherLowerPracticeStore practice, TimeProvider clock)
{
    private async Task<IReadOnlyList<HigherLowerDefinition>> Generate(CancellationToken ct)
    {
        var season = HigherLowerRules.LastCompletedSeason(clock.GetUtcNow().UtcDateTime);
        return HigherLowerRules.Generate(await statistics.GetSeasonAsync(season, ct), season, new Random(RandomNumberGenerator.GetInt32(int.MaxValue)));
    }
    public Task<HigherLowerDto> DailyAsync(DailyAttemptIdentity identity, HigherLowerCommand? command, CancellationToken ct)
    {
        if (identity.GuestId == Guid.Empty) throw new ArgumentException("A guest identity is required.");
        var date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return repository.WithLockAsync($"daily-attempt:{HigherLowerRules.Game}:{date:yyyy-MM-dd}:{identity.AttemptId}", async () =>
        {
            var attempt = await repository.FindOrClaimAsync(HigherLowerRules.Game, identity, date, ct);
            if (attempt is null)
            {
                if (command is not null) throw new ArgumentException("Start today's challenge first.");
                // Guest and ranked question sets differ; a viewed guest attempt is still claimed as unranked.
                var key = identity.Ranked ? "higher-lower-ranked" : HigherLowerRules.Game;
                var challenge = await repository.GetOrCreateChallengeAsync(key, date, async () => JsonSerializer.Serialize(await Generate(ct)), ct);
                attempt = new() { Game = HigherLowerRules.Game, Date = date, Challenge = challenge, ChallengeId = challenge.Id, StateJson = JsonSerializer.Serialize(new HigherLowerState()) };
                identity.Initialize(attempt); repository.Add(attempt);
            }
            var definitions = JsonSerializer.Deserialize<List<HigherLowerDefinition>>(attempt.Challenge.DefinitionJson)!;
            var state = JsonSerializer.Deserialize<HigherLowerState>(attempt.StateJson)!;
            if (command is not null)
            {
                if (command.ChallengeId != attempt.ChallengeId) throw new ArgumentException("Today's challenge changed. Reload saved progress.");
                HigherLowerRules.Apply(state,definitions,command);
            }
            attempt.StateJson = JsonSerializer.Serialize(state); attempt.Score = state.Score; attempt.Completed = state.Completed;
            attempt.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
            if (state.Completed) attempt.CompletedAtUtc ??= attempt.UpdatedAtUtc;
            await repository.SaveAsync(ct);
            return View(attempt.Id,attempt.ChallengeId,date,state,definitions,attempt.LeaderboardEligible);
        },ct);
    }
    public async Task<HigherLowerDto> PracticeAsync(Guid owner, Guid? session, HigherLowerCommand? command, CancellationToken ct)
    {
        if (session is null) session = practice.Add(owner,await Generate(ct));
        var run = practice.Find(session.Value,owner);
        await run.Gate.WaitAsync(ct);
        try
        {
            if (command is not null) HigherLowerRules.Apply(run.State,run.Questions,command);
            return View(session.Value,0,DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime),run.State,run.Questions,false);
        }
        finally { run.Gate.Release(); }
    }
    private static HigherLowerDto View(Guid id,long challenge,DateOnly date,HigherLowerState state,IReadOnlyList<HigherLowerDefinition> questions,bool eligible) =>
        new(id,challenge,date,date.AddDays(1).ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc),state.Index+1,10,state.PointsAtRisk,state.Score,
            state.Completed,state.Answered,eligible,state.Completed ? null : questions[state.Index].Question,state.LastResult);
}
