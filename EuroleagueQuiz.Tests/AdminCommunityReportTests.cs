using EuroleagueQuiz.Api.Administration;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace EuroleagueQuiz.Tests;

public sealed class AdminCommunityReportTests
{
    private static readonly DateOnly From = new(2026,12,1);
    private static readonly DateOnly To = new(2026,12,7);
    private static readonly DateTime Generated = new(2026,12,7,12,0,0,DateTimeKind.Utc);
    [Fact]
    public void Totals_daily_chart_and_game_chart_reconcile_and_ties_are_not_a_single_winner()
    {
        CommunityCount[] rows=[new(From,"grid",3),new(From.AddDays(2),"higher-lower",2),new(To,"team-history",3),
            new(From.AddDays(-1),"grid",999),new(To.AddDays(1),"grid",999),new(From,"unknown",999)];
        var report=CommunityReportBuilder.Build(From,To,Generated,rows,4,6,From.ToDateTime(TimeOnly.MinValue),From.ToDateTime(TimeOnly.MinValue));
        Assert.Equal(8,report.TotalGameRuns);Assert.Equal(8,report.Daily.Sum(x=>x.GameRuns));Assert.Equal(8,report.Games.Sum(x=>x.GameRuns));
        Assert.Equal(7,report.Daily.Count);Assert.Equal(4,report.Daily.Count(x=>x.GameRuns==0));
        Assert.Equal(new[]{"Player Grid","Team History"},report.MostPlayed);
        Assert.Contains("tied at 3",report.PostText);Assert.Equal(4,report.NewVerifiedAccounts);Assert.Equal(6,report.GuestIdentities);
        Assert.Contains("new verified player accounts",report.PostText);Assert.Contains("guest browser/app identities",report.PostText);
    }
    [Fact]
    public void Empty_period_and_incomplete_tracking_do_not_invent_growth_or_popular_games()
    {
        var report=CommunityReportBuilder.Build(From,To,Generated,[],0,0,null,null);
        Assert.Empty(report.MostPlayed);Assert.All(report.Games,game=>Assert.Equal(0,game.Share));
        Assert.All(report.Daily,day=>Assert.Equal(0,day.GameRuns));Assert.Contains("No game runs were recorded",report.PostText);
        Assert.Contains("not backfilled",report.PostText);Assert.Contains(report.Notes,note=>note.Contains("not unique people"));
        Assert.Contains(report.Notes,note=>note.Contains("no audit tracking"));
    }
    [Fact]
    public void Single_leader_and_partial_tracking_are_explicit()
    {
        var report=CommunityReportBuilder.Build(From,To,Generated,[new(From,"grid",3),new(To,"higher-lower",1)],2,3,
            From.AddDays(2).ToDateTime(TimeOnly.MinValue),Generated);
        Assert.Single(report.MostPlayed);Assert.Equal("Player Grid",report.MostPlayed[0]);Assert.Contains("75%",report.PostText);
        Assert.Contains(report.Notes,note=>note.Contains("before tracking began"));Assert.Contains("available tracking period",report.PostText);
    }
    [Fact]
    public void Practice_start_retries_are_deduplicated_before_selecting_the_period()
    {
        var user=Guid.NewGuid();var other=Guid.NewGuid();var session=Guid.NewGuid().ToString();
        AuditLog Log(Guid? actor,string id,DateTime at,string action="Game.GridPracticeStarted",string type="User")=>new(at,actor,type,action,"Started","PracticeGameSession",id,null,null);
        var start=From.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc);
        var logs=new[]{Log(user,session,start.AddDays(-1)),Log(user,session,start),Log(other,session,start),
            Log(other,session,start.AddHours(1)),Log(user,Guid.NewGuid().ToString(),start),
            Log(user,session,start,"Game.GridPracticeCompleted"),Log(null,session,start,type:"Guest")};
        var runs=CommunityReportQueries.PracticeRuns(logs.AsQueryable()).Where(x=>x.StartedAtUtc>=start).ToList();
        Assert.Equal(2,runs.Count);
    }
    [Fact]
    public void Practice_deduplication_date_filter_and_daily_chart_translate_to_postgresql()
    {
        using var db=Context();var start=From.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc);
        var query=CommunityReportQueries.PracticeRuns(db.AuditLogs).Where(x=>x.StartedAtUtc>=start)
            .GroupBy(x=>new{Date=x.StartedAtUtc.Date,x.Action}).Select(g=>new{g.Key.Date,g.Key.Action,Count=g.Count()});
        var sql=query.ToQueryString();Assert.Contains("GROUP BY",sql,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("min(",sql,StringComparison.OrdinalIgnoreCase);Assert.Contains("date_trunc",sql,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("UTC",sql,StringComparison.OrdinalIgnoreCase);
    }
    [Theory]
    [InlineData(0)] [InlineData(6)] [InlineData(91)]
    public async Task Invalid_report_windows_are_rejected_without_accessing_the_database(int days)
    {
        using var db=Context();var service=new AdminCommunityReportService(db,TimeProvider.System);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.GetAsync(days,default));
    }
    [Fact]
    public void Audience_counts_shares_and_post_are_separate_from_saved_attempt_totals()
    {
        var report = CommunityReportBuilder.Build(From,To,Generated,[new(From,"grid",5)],0,0,null,null,
            new CommunityReportAudience(8,2));
        Assert.Equal(5,report.TotalGameRuns);
        Assert.Equal(10,report.Audience.TotalGameStarts);
        Assert.Equal(80m,report.Audience.RegisteredShare);
        Assert.Equal(20m,report.Audience.GuestShare);
        Assert.Contains("8 from registered players (80%)",report.PostText);
        Assert.Contains("2 from guests (20%)",report.PostText);
        Assert.Contains(report.Notes,x=>x.Contains("claimed by an account"));
        Assert.Equal(0,new CommunityReportAudience(0,0).RegisteredShare);
        Assert.Equal(0,new CommunityReportAudience(0,0).GuestShare);
    }

    [Fact]
    public void Audience_starts_deduplicate_retries_before_dates_and_do_not_add_completions()
    {
        var user=Guid.NewGuid();var other=Guid.NewGuid();var start=From.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc);
        AuditLog Log(Guid? actor,string actorType,string action,string type,string id,DateTime at)=>new(at,actor,actorType,action,"Started",type,id,null,null);
        var guestKey=$"{Guid.NewGuid():D}:grid:2026-12-01:1";
        var oldKey=$"{Guid.NewGuid():D}:grid:2026-11-30:2";
        AuditLog[] logs=[
            Log(user,"User","Game.GridRankedStarted","DailyGridChallenge","1",start),
            Log(user,"User","Game.GridRankedStarted","DailyGridChallenge","1",start.AddHours(1)),
            Log(other,"User","Game.GridRankedStarted","DailyGridChallenge","1",start),
            Log(user,"User","Game.GridRankedCompleted","DailyGridAttempt","9",start),
            Log(user,"User","Game.TeamHistoryDailyStarted","DailyGameChallenge","2",start),
            Log(user,"User","Game.GridDailyStarted","DailyGridChallenge","3",start.AddDays(-1)),
            Log(user,"User","Game.GridDailyStarted","DailyGridChallenge","3",start),
            Log(null,"Guest","Game.GridGuestStarted","GuestGameAttempt",guestKey,start),
            Log(null,"Guest","Game.GridGuestStarted","GuestGameAttempt",guestKey,start.AddHours(1)),
            Log(null,"Guest","Game.GridGuestCompleted","GuestGameAttempt",guestKey,start),
            Log(null,"Guest","Game.GridGuestStarted","GuestGameAttempt",oldKey,start.AddDays(-1)),
            Log(null,"Guest","Game.GridGuestStarted","GuestGameAttempt",oldKey,start),
            Log(null,"Guest","Game.GridGuestCompleted","GuestGameAttempt",$"{Guid.NewGuid():D}:grid:2026-12-01:4",start),
            Log(null,"User","Game.GridDailyStarted","DailyGridChallenge","1",start),
            Log(user,"User","Auth.LoginSucceeded","DailyGridChallenge","4",start)
        ];
        Assert.Equal(3,CommunityReportQueries.RegisteredDailyStarts(logs.AsQueryable()).Count(x=>x.StartedAtUtc>=start));
        Assert.Single(CommunityReportQueries.GuestStarts(logs.AsQueryable()).Where(x=>x.StartedAtUtc>=start));
    }

    [Fact]
    public void Audience_start_queries_translate_to_postgresql_with_grouping_before_date_filter()
    {
        using var db=Context();var start=From.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc);
        var players=db.Users.Where(x=>!x.IsDeleted).Select(x=>x.Id);
        var queries=new[]{CommunityReportQueries.GuestStarts(db.AuditLogs),
            CommunityReportQueries.RegisteredDailyStarts(db.AuditLogs.Where(x=>x.ActorUserId.HasValue&&players.Contains(x.ActorUserId.Value)))};
        foreach(var query in queries)
        {
            var sql=query.Where(x=>x.StartedAtUtc>=start).ToQueryString();
            Assert.Contains("GROUP BY",sql,StringComparison.OrdinalIgnoreCase);
            Assert.Contains("min(",sql,StringComparison.OrdinalIgnoreCase);
        }
    }
    [Theory]
    [InlineData(2026,12,7,30,2026,11,18)]
    [InlineData(2026,12,7,90,2026,11,18)]
    [InlineData(2026,12,7,7,2026,12,1)]
    [InlineData(2026,12,17,30,2026,11,18)]
    [InlineData(2026,12,18,30,2026,11,19)]
    [InlineData(2027,3,1,90,2026,12,2)]
    [InlineData(2026,11,18,30,2026,11,18)]
    public void Reporting_window_excludes_dates_before_tracking_but_keeps_rolling_forward(
        int year,int month,int day,int days,int startYear,int startMonth,int startDay)
    {
        Assert.Equal(new DateOnly(startYear,startMonth,startDay),
            CommunityReportWindow.StartDate(new DateOnly(year,month,day),days));
    }

    [Fact]
    public void Current_thirty_day_report_has_twenty_days_and_matching_export_period()
    {
        var from=CommunityReportWindow.StartDate(To,30);
        var report=CommunityReportBuilder.Build(from,To,Generated,
            [new(new DateOnly(2026,11,17),"grid",999),new(from,"grid",2),new(To,"grid",3)],0,0,null,null);
        Assert.Equal(new DateOnly(2026,11,18),report.FromDate);
        Assert.Equal(20,report.Daily.Count);
        Assert.Equal(from,report.Daily[0].Date);
        Assert.Equal(5,report.TotalGameRuns);
        Assert.Equal("18 Nov 2026 – 7 Dec 2026",report.PeriodLabel);
        Assert.Contains(report.PeriodLabel,report.PostText);
    }
    private static EuroleagueDbContext Context()=>new(new DbContextOptionsBuilder<EuroleagueDbContext>()
        .UseNpgsql("Host=localhost;Database=report_translation_only;Username=test;Password=test").Options);
}
