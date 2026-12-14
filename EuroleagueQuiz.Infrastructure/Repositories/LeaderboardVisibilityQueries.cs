using EuroleagueQuiz.Infrastructure.Identity;

namespace EuroleagueQuiz.Infrastructure.Repositories;

public static class LeaderboardVisibilityQueries
{
    // This preference is only for the public board. League membership controls private boards.
    public static IQueryable<ApplicationUser> VisibleUsers(IQueryable<ApplicationUser> users, Guid? leagueId)
    {
        var active = users.Where(user => !user.IsDeleted);
        return leagueId.HasValue ? active : active.Where(user => !user.HideFromGlobalLeaderboard);
    }
}
