using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Identity;
using EuroleagueQuiz.Infrastructure.Persistence;
using EuroleagueQuiz.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace EuroleagueQuiz.Tests;

public sealed class DuelHistoryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Opponent_name_is_resolved_for_both_host_and_invited_player(bool host)
    {
        var me = Guid.NewGuid(); var other = Guid.NewGuid();
        var matches = new[] { new DuelMatchResult { HostId = host ? me : other, OpponentId = host ? other : me } }.AsQueryable();
        var users = new[] { new ApplicationUser { Id = me, DisplayName = "Viewer" },
            new ApplicationUser { Id = other, DisplayName = "Other Player", Nickname = "HoopFan" } }.AsQueryable();
        Assert.Equal("HoopFan", Assert.Single(DuelHistoryQueries.ForUser(matches, users, me)).OpponentName);
    }

    [Theory]
    [InlineData(false, "Other Player")]
    [InlineData(true, "Deleted player")]
    public void Names_fall_back_and_deleted_accounts_are_not_exposed(bool deleted, string expected)
    {
        var me = Guid.NewGuid(); var other = Guid.NewGuid();
        var matches = new[] { new DuelMatchResult { HostId = me, OpponentId = other } }.AsQueryable();
        var users = new[] { new ApplicationUser { Id = other, DisplayName = "Other Player", IsDeleted = deleted } }.AsQueryable();
        Assert.Equal(expected, Assert.Single(DuelHistoryQueries.ForUser(matches, users, me)).OpponentName);
        Assert.Equal("Unavailable player", Assert.Single(DuelHistoryQueries.ForUser(matches, Array.Empty<ApplicationUser>().AsQueryable(), me)).OpponentName);
    }

    [Fact]
    public void History_is_private_and_pages_do_not_overlap()
    {
        var me = Guid.NewGuid(); var other = Guid.NewGuid();
        var matches = Enumerable.Range(0, 23).Select(i => new DuelMatchResult { Id = Guid.NewGuid(), HostId = me,
            OpponentId = other, FinishedAtUtc = DateTime.UtcNow.AddMinutes(-i) }).Append(new DuelMatchResult
            { HostId = Guid.NewGuid(), OpponentId = other }).AsQueryable();
        var users = Array.Empty<ApplicationUser>().AsQueryable();
        var query = DuelHistoryQueries.ForUser(matches, users, me);
        Assert.Equal(23, query.Count());
        var pages = Enumerable.Range(0, 3).Select(i => DuelHistoryQueries.ForUser(matches, users, me, skip: i * 10, take: 10).ToArray()).ToArray();
        Assert.Equal(new[] { 10, 10, 3 }, pages.Select(p => p.Length));
        Assert.Equal(23, pages.SelectMany(p => p).Select(m => m.Id).Distinct().Count());
    }

    [Fact]
    public void Postgres_projects_opponent_names_with_paging_in_one_query()
    {
        using var db = new EuroleagueDbContext(new DbContextOptionsBuilder<EuroleagueDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only;Username=test;Password=test").Options);
        var sql = DuelHistoryQueries.ForUser(db.DuelMatchResults, db.Users, Guid.NewGuid(), skip: 10, take: 10).ToQueryString();
        Assert.Contains("AspNetUsers", sql); Assert.Contains("Nickname", sql);
        Assert.Contains("LIMIT", sql); Assert.Contains("OFFSET", sql);
    }
}
