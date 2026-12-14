using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Application.Services;

public sealed class PlayerGuessCollector(TimeProvider clock) : IPlayerGuessCollector
{
    private readonly Dictionary<Guid, PlayerGuessEvent> events = [];
    public IReadOnlyList<PlayerGuessEvent> Events => events.Values.ToArray();
    public void Add(string game, long playerId, Guid? commandId = null)
    {
        if (playerId <= 0 || game is not ("grid" or "team-history" or "mystery-player" or "five-player")) return;
        var id = commandId is Guid value && value != Guid.Empty ? value : Guid.NewGuid();
        events.TryAdd(id, new() { Id = id, PlayerId = playerId, Game = game, OccurredAtUtc = clock.GetUtcNow().UtcDateTime });
    }
}
