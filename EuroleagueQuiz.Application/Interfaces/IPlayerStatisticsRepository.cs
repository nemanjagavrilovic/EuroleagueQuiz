using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Application.Interfaces;
public interface IPlayerStatisticsRepository
{
    Task<IReadOnlyList<PlayerSeasonStatistics>> GetSeasonAsync(int season, CancellationToken ct);
    Task ReplaceSeasonAsync(int season, IReadOnlyList<PlayerSeasonStatistics> rows, CancellationToken ct);
}
