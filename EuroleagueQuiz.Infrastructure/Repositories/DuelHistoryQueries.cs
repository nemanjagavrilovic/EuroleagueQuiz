using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Domain.Repositories;
using EuroleagueQuiz.Infrastructure.Identity;

namespace EuroleagueQuiz.Infrastructure.Repositories;

public static class DuelHistoryQueries
{
    public static IQueryable<DuelHistoryEntry> ForUser(IQueryable<DuelMatchResult> matches,
        IQueryable<ApplicationUser> users, Guid user, int skip = 0, int? take = null)
    {
        var query = matches.Where(m => m.HostId == user || m.OpponentId == user)
            .OrderByDescending(m => m.FinishedAtUtc).ThenBy(m => m.Id).AsQueryable();
        if (skip > 0) query = query.Skip(skip);
        if (take.HasValue) query = query.Take(take.Value);
        return query.Select(m => new DuelHistoryEntry(m.Id, m.RoomId, m.HostId, m.OpponentId,
            users.Where(u => u.Id == (m.HostId == user ? m.OpponentId : m.HostId))
                .Select(u => u.IsDeleted ? "Deleted player" : (u.Nickname ?? u.DisplayName)).FirstOrDefault() ?? "Unavailable player",
            m.WinnerId, m.Outcome, m.Difficulty, m.FinishedAtUtc));
    }
}
