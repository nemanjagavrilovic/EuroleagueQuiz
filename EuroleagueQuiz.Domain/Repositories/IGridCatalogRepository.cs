using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Domain.Repositories;

public sealed record GridCatalogPlayer(long Id, string DisplayName, string? FirstName, string? LastName);
public sealed record GridCatalogMembership(long PlayerId, long TeamId, long SeasonId, int StartYear);
public sealed record GridCatalogData(IReadOnlyList<Team> Teams, IReadOnlyList<GridCatalogPlayer> Players, IReadOnlyList<GridCatalogMembership> Memberships);
public interface IGridCatalogRepository
{
    Task<GridCatalogData> ReadAsync(CancellationToken cancellationToken);
}
