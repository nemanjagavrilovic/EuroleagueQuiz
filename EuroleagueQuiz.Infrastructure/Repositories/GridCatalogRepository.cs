using EuroleagueQuiz.Domain.Repositories;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace EuroleagueQuiz.Infrastructure.Repositories;

// Read only the columns needed for generation. Avoid materializing a joined
// Player/Team/Season object graph for every player-team-season relationship.
public sealed class GridCatalogRepository(EuroleagueDbContext db) : IGridCatalogRepository
{
    public async Task<GridCatalogData> ReadAsync(CancellationToken ct)
    {
        var teams = await db.Teams.AsNoTracking().ToListAsync(ct);
        var players = await db.Players.AsNoTracking().Select(p => new GridCatalogPlayer(p.Id, p.DisplayName, p.FirstName, p.LastName)).ToListAsync(ct);
        var memberships = await db.PlayerTeamSeasons.AsNoTracking()
            .Select(p => new GridCatalogMembership(p.PlayerId, p.TeamId, p.SeasonId, p.Season.StartYear)).ToListAsync(ct);
        return new(teams, players, memberships);
    }
}
