using EuroleagueQuiz.Infrastructure.Identity;
using EuroleagueQuiz.Infrastructure.Persistence;
using EuroleagueQuiz.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace EuroleagueQuiz.Tests;

public sealed class LeaderboardVisibilityTests
{
    [Fact]
    public void Global_board_excludes_hidden_users_but_league_boards_keep_them()
    {
        var visible = new ApplicationUser { Id = Guid.NewGuid(), DisplayName = "Visible" };
        var hidden = new ApplicationUser { Id = Guid.NewGuid(), DisplayName = "Hidden", HideFromGlobalLeaderboard = true };
        var deleted = new ApplicationUser { Id = Guid.NewGuid(), DisplayName = "Deleted", IsDeleted = true };
        var users = new[] { visible, hidden, deleted }.AsQueryable();
        Assert.Equal(new[] { visible.Id }, LeaderboardVisibilityQueries.VisibleUsers(users, null).Select(u => u.Id));
        Assert.Equal(new[] { visible.Id, hidden.Id }, LeaderboardVisibilityQueries.VisibleUsers(users, Guid.NewGuid()).Select(u => u.Id));
        hidden.HideFromGlobalLeaderboard = false;
        Assert.Equal(2, LeaderboardVisibilityQueries.VisibleUsers(users, null).Count());
    }

    [Fact]
    public void Visibility_filter_translates_to_postgresql_without_connecting()
    {
        using var db = new EuroleagueDbContext(new DbContextOptionsBuilder<EuroleagueDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only;Username=unused;Password=unused").Options);
        var global = LeaderboardVisibilityQueries.VisibleUsers(db.Users, null).Select(u => u.Id).ToQueryString();
        var league = LeaderboardVisibilityQueries.VisibleUsers(db.Users, Guid.NewGuid()).Select(u => u.Id).ToQueryString();
        Assert.Contains("HideFromGlobalLeaderboard", global);
        Assert.DoesNotContain("HideFromGlobalLeaderboard", league);
        Assert.Contains("IsDeleted", global);
        Assert.Contains("IsDeleted", league);
    }
}
