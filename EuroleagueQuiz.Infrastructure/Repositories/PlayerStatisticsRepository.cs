using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace EuroleagueQuiz.Infrastructure.Repositories;
public sealed class PlayerStatisticsRepository(EuroleagueDbContext db) : IPlayerStatisticsRepository
{
    public async Task<IReadOnlyList<PlayerSeasonStatistics>> GetSeasonAsync(int season, CancellationToken ct) =>
        await db.PlayerSeasonStatistics.AsNoTracking().Where(x => x.SeasonStartYear == season).OrderBy(x => x.PlayerExternalId).ToListAsync(ct);
    public Task ReplaceSeasonAsync(int season, IReadOnlyList<PlayerSeasonStatistics> rows, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({880000L + season})", ct);
            await db.PlayerSeasonStatistics.Where(x => x.SeasonStartYear == season).ExecuteDeleteAsync(ct);
            // Fresh instances keep retries independent of IDs assigned during a failed commit.
            foreach (var row in rows)
            {
                var copy = System.Text.Json.JsonSerializer.Deserialize<PlayerSeasonStatistics>(System.Text.Json.JsonSerializer.Serialize(row))!;
                copy.Id = 0; db.PlayerSeasonStatistics.Add(copy);
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });
}
