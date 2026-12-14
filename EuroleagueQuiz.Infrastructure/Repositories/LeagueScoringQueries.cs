using Microsoft.EntityFrameworkCore;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Persistence;
namespace EuroleagueQuiz.Infrastructure.Repositories;

public static class LeagueScoringQueries
{
    // SpecifyKind(Unspecified) translates timestamptz to AT TIME ZONE 'UTC' before extracting its date.
    // Do not cast timestamptz directly to date: that would depend on the database session timezone.
    public static IQueryable<DailyGridAttempt> Grid(IQueryable<DailyGridAttempt> query,EuroleagueDbContext db,Guid leagueId)=>
        query.Where(x=>db.LeagueGames.Any(g=>g.LeagueId==leagueId&&g.Game=="grid")
            &&db.LeagueMembers.Any(m=>m.LeagueId==leagueId&&m.UserId==x.UserId&&DateOnly.FromDateTime(DateTime.SpecifyKind(m.JoinedAtUtc,DateTimeKind.Unspecified))<=x.Date));
    public static IQueryable<DailyGameAttempt> Games(IQueryable<DailyGameAttempt> query,EuroleagueDbContext db,Guid leagueId)=>
        query.Where(x=>db.LeagueGames.Any(g=>g.LeagueId==leagueId&&g.Game==x.Game)
            &&db.LeagueMembers.Any(m=>m.LeagueId==leagueId&&m.UserId==x.UserId&&DateOnly.FromDateTime(DateTime.SpecifyKind(m.JoinedAtUtc,DateTimeKind.Unspecified))<=x.Date));
}
