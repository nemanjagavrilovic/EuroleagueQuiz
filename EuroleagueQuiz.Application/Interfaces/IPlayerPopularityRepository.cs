using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Application.Interfaces;

public interface IPlayerGuessCollector
{
    void Add(string game, long playerId, Guid? commandId = null);
}
public interface IPlayerPopularityRepository
{
    Task RecordAsync(IReadOnlyList<PlayerGuessEvent> events, CancellationToken ct);
    Task<PlayerPopularityPage> GetAsync(string period, DateOnly? from, DateOnly to, int page, CancellationToken ct);
}
