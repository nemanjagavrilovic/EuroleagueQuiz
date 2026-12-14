using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace EuroleagueQuiz.Infrastructure.Repositories;

public sealed class PlayerPopularityRepository(EuroleagueDbContext db) : IPlayerPopularityRepository
{
    public async Task RecordAsync(IReadOnlyList<PlayerGuessEvent> events, CancellationToken ct)
    {
        foreach (var item in events)
            // Retry-safe command IDs; unknown player IDs never create statistics or a foreign-key error.
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"PlayerGuessEvents\" (\"Id\",\"PlayerId\",\"Game\",\"OccurredAtUtc\") SELECT {item.Id},p.\"Id\",{item.Game},{item.OccurredAtUtc} FROM \"Players\" p WHERE p.\"Id\"={item.PlayerId} ON CONFLICT (\"Id\") DO NOTHING", ct);
    }
    public async Task<PlayerPopularityPage> GetAsync(string period, DateOnly? from, DateOnly to, int page, CancellationToken ct)
    {
        const int size = 10;
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var events = db.PlayerGuessEvents.AsNoTracking().Where(x => x.OccurredAtUtc < end);
        if (from.HasValue) { var start = from.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); events = events.Where(x => x.OccurredAtUtc >= start); }
        var groups = events.GroupBy(x => x.PlayerId).Select(g => new { PlayerId=g.Key, Selections=g.LongCount() });
        var total = await events.LongCountAsync(ct);
        var players = await groups.CountAsync(ct);
        var pages = Math.Max(1,(int)Math.Ceiling(players/(double)size)); page=Math.Min(page,pages);
        var rows = await (from score in groups join player in db.Players.AsNoTracking() on score.PlayerId equals player.Id
            orderby score.Selections descending, player.Id
            select new { Player=player, score.Selections }).Skip((page-1)*size).Take(size).ToListAsync(ct);
        var started = await db.PlayerGuessEvents.Select(x=>(DateTime?)x.OccurredAtUtc).MinAsync(ct);
        return new(period,from,to,started,total,players,page,pages,rows.Select((x,i)=>new PlayerPopularityEntry((page-1)*size+i+1,PlayerDto.FromEntity(x.Player),x.Selections)).ToArray());
    }
}
