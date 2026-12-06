using System.Text;
using System.Text.Json;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Domain.Repositories;
namespace EuroleagueQuiz.Tests;

public sealed class HigherLowerTests
{
    private static IReadOnlyList<HigherLowerDefinition> Questions => Enumerable.Range(0,10)
        .Select(i => new HigherLowerDefinition(new("Player " + i,"P" + i,"2025–26","Points per game","",10,20),12,null)).ToList();
    private static HigherLowerCommand Command(int number,string action,Guid? id = null) => new(1,id ?? Guid.NewGuid(),number,action);
    [Fact]
    public void Mistake_resets_risk_but_remaining_questions_can_be_played_and_banked()
    {
        var state = new HigherLowerState();
        HigherLowerRules.Apply(state,Questions,Command(1,"higher")); Assert.Equal(10,state.PointsAtRisk); Assert.Equal(0,state.Score);
        HigherLowerRules.Apply(state,Questions,Command(1,"next"));
        HigherLowerRules.Apply(state,Questions,Command(2,"lower")); Assert.Equal(0,state.PointsAtRisk); Assert.False(state.Completed);
        HigherLowerRules.Apply(state,Questions,Command(2,"next"));
        HigherLowerRules.Apply(state,Questions,Command(3,"higher"));
        HigherLowerRules.Apply(state,Questions,Command(3,"bank"));
        Assert.True(state.Completed); Assert.Equal(10,state.Score);
        HigherLowerRules.Apply(state,Questions,Command(3,"next")); Assert.Equal(10,state.Score); Assert.Equal(2,state.Index);
    }
    [Theory]
    [InlineData(false,100)] [InlineData(true,0)]
    public void Tenth_answer_automatically_banks_remaining_points(bool lastWrong,int expected)
    {
        var state = new HigherLowerState();
        for (var i=1;i<=10;i++)
        {
            HigherLowerRules.Apply(state,Questions,Command(i,lastWrong && i==10 ? "lower" : "higher"));
            if (i<10) HigherLowerRules.Apply(state,Questions,Command(i,"next"));
        }
        Assert.True(state.Completed); Assert.Equal(expected,state.Score); Assert.Equal(9,state.Index);
    }
    [Fact]
    public void Duplicate_commands_cannot_earn_points_or_skip_questions_twice()
    {
        var state = new HigherLowerState(); var guess = Command(1,"higher");
        HigherLowerRules.Apply(state,Questions,guess); HigherLowerRules.Apply(state,Questions,guess);
        Assert.Equal(10,state.PointsAtRisk);
        Assert.Throws<ArgumentException>(() => HigherLowerRules.Apply(state,Questions,Command(1,"lower")));
        var next = Command(1,"next"); HigherLowerRules.Apply(state,Questions,next); HigherLowerRules.Apply(state,Questions,next);
        Assert.Equal(1,state.Index);
        Assert.Throws<ArgumentException>(() => HigherLowerRules.Apply(state,Questions,Command(1,"higher")));
        Assert.Throws<ArgumentException>(() => HigherLowerRules.Apply(state,Questions,Command(2,"next")));
    }
    [Fact]
    public void Invalid_actions_and_empty_bank_do_not_consume_a_question()
    {
        var state = new HigherLowerState();
        foreach(var action in new[]{"bank","next","invalid"}) Assert.Throws<ArgumentException>(() => HigherLowerRules.Apply(state,Questions,Command(1,action)));
        Assert.Throws<ArgumentException>(() => HigherLowerRules.Apply(state,Questions,Command(1,"higher",Guid.Empty)));
        Assert.Equal(0,state.Index); Assert.Empty(state.Commands);
    }
    [Fact]
    public void Generated_questions_have_unique_players_balanced_answers_no_ties_and_sample_limits()
    {
        var rows = Enumerable.Range(0,30).Select(i => new PlayerSeasonStatistics { PlayerExternalId="P"+i,PlayerName="Player "+i,
            GamesPlayed=20,Points=200+i,Assists=70,Rebounds=90,FreeThrowsMade=40,FreeThrowsAttempted=50,
            TwoPointsMade=60,TwoPointsAttempted=100,ThreePointsMade=30,ThreePointsAttempted=80 }).ToList();
        for (var seed=0;seed<100;seed++)
        {
            var questions = HigherLowerRules.Generate(rows,2025,new Random(seed));
            Assert.Equal(10,questions.Select(x => x.Question.PlayerExternalId).Distinct().Count());
            Assert.Equal(5,questions.Count(x => x.ActualValue > x.Question.Threshold));
            Assert.All(questions,x => { Assert.NotEqual(x.ActualValue,x.Question.Threshold);Assert.True(x.Question.Threshold>0); });
        }
        Assert.Throws<InvalidOperationException>(() => HigherLowerRules.Generate(rows.Take(9).ToList(),2025,new Random(1)));
    }
    [Theory]
    [InlineData(2026,12,2025)] [InlineData(2027,1,2025)] [InlineData(2027,7,2026)]
    public void Only_last_completed_season_is_selected(int year,int month,int expected) =>
        Assert.Equal(expected,HigherLowerRules.LastCompletedSeason(new(year,month,1)));

    [Fact]
    public async Task Daily_run_is_shared_saved_idempotent_and_guest_claim_is_unranked()
    {
        var repo = new MemoryRepository(); var clock = new Clock(); using var store = new HigherLowerPracticeStore();
        var service = new HigherLowerService(repo,new Statistics(),store,clock); var guest = Guid.NewGuid();
        var first = await service.DailyAsync(guest,null,default);
        Assert.False(first.LeaderboardEligible); Assert.Null(first.LastResult);
        Assert.DoesNotContain("ActualValue",JsonSerializer.Serialize(first));
        var other = await service.DailyAsync(Guid.NewGuid(),null,default); Assert.Equal(first.ChallengeId,other.ChallengeId); Assert.Equal(first.Question,other.Question);
        var definition = JsonSerializer.Deserialize<List<HigherLowerDefinition>>(repo.Challenges[0].DefinitionJson)![0];
        var request = new HigherLowerCommand(first.ChallengeId,Guid.NewGuid(),1,definition.ActualValue > definition.Question.Threshold ? "higher" : "lower");
        await Task.WhenAll(Enumerable.Range(0,5).Select(_ => service.DailyAsync(guest,request,default)));
        var resumed = await service.DailyAsync(guest,null,default); Assert.Equal(10,resumed.PointsAtRisk); Assert.Equal(0,resumed.Score);
        var claimed = await service.DailyAsync(new(guest,Guid.NewGuid(),true),null,default); Assert.False(claimed.LeaderboardEligible); Assert.Equal(10,claimed.PointsAtRisk);
        clock.Now = clock.Now.AddDays(1);
        await Assert.ThrowsAsync<ArgumentException>(() => service.DailyAsync(guest,request,default));
    }
    [Fact]
    public async Task Ranked_bank_counts_only_final_points_and_practice_is_owner_bound()
    {
        var repo = new MemoryRepository(); using var store = new HigherLowerPracticeStore();
        var service = new HigherLowerService(repo,new Statistics(),store,new Clock()); var user = Guid.NewGuid();
        var first = await service.DailyAsync(new(Guid.NewGuid(),user,true),null,default);
        var q = JsonSerializer.Deserialize<List<HigherLowerDefinition>>(repo.Challenges[0].DefinitionJson)![0];
        await service.DailyAsync(new(Guid.NewGuid(),user,true),new(first.ChallengeId,Guid.NewGuid(),1,q.ActualValue>q.Question.Threshold?"higher":"lower"),default);
        var result = await service.DailyAsync(new(Guid.NewGuid(),user,true),new(first.ChallengeId,Guid.NewGuid(),1,"bank"),default);
        Assert.True(result.Completed);Assert.True(result.LeaderboardEligible);Assert.Equal(10,result.Score);
        var practice = await service.PracticeAsync(user,null,null,default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PracticeAsync(Guid.NewGuid(),practice.SessionId,null,default));
        Assert.Equal(practice.SessionId,(await service.PracticeAsync(user,practice.SessionId,null,default)).SessionId);
        Assert.False(practice.LeaderboardEligible);
    }
    [Fact]
    public void Csv_import_combines_transferred_player_totals_preserves_ids_and_ignores_supplied_averages()
    {
        var csv = new StringBuilder("season_code,player_id,player,team_id,games_played,points,assists,total_rebounds,free_throws_made,free_throws_attempted,two_points_made,two_points_attempted,three_points_made,three_points_attempted\n");
        for(var i=0;i<10;i++) csv.AppendLine($"E2025,00{i},\"LAST, FIRST\",A,10,30,5,7,10,20,10,20,0,0");
        csv.AppendLine("E2025,000,\"LAST, FIRST\",B,5,15,2,3,5,10,5,10,0,0");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv.ToString()));
        var rows = PlayerStatisticsImportService.Parse(stream,2025); var row = rows.Single(x => x.PlayerExternalId=="000");
        Assert.Equal(15,row.GamesPlayed);Assert.Equal(45,row.Points);Assert.Equal(30,row.FreeThrowsAttempted);Assert.Equal("FIRST LAST",row.PlayerName);
        csv.AppendLine("E2025,000,\"LAST, FIRST\",B,5,15,2,3,5,10,5,10,0,0");
        using var duplicate = new MemoryStream(Encoding.UTF8.GetBytes(csv.ToString()));
        Assert.Throws<ArgumentException>(() => PlayerStatisticsImportService.Parse(duplicate,2025));
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026,12,4,12,0,0,TimeSpan.Zero);public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class Statistics : IPlayerStatisticsRepository
    {
        public Task<IReadOnlyList<PlayerSeasonStatistics>> GetSeasonAsync(int year,CancellationToken ct) => Task.FromResult<IReadOnlyList<PlayerSeasonStatistics>>(Enumerable.Range(0,30).Select(i=> new PlayerSeasonStatistics { PlayerExternalId="P"+i,PlayerName="Name "+i,GamesPlayed=20,Points=200,Assists=40,Rebounds=80 }).ToList());
        public Task ReplaceSeasonAsync(int year,IReadOnlyList<PlayerSeasonStatistics> rows,CancellationToken ct)=>throw new NotSupportedException();
    }
    private sealed class MemoryRepository : IDailyGameRepository
    {
        private readonly SemaphoreSlim gate=new(1);public List<DailyGameChallenge> Challenges {get;}=[];private readonly List<DailyGameAttempt> attempts=[];
        public async Task<T> WithLockAsync<T>(string key,Func<Task<T>> action,CancellationToken ct) { await gate.WaitAsync(ct);try{return await action();}finally{gate.Release();} }
        public Task<DailyGameAttempt?> FindAttemptAsync(string game,Guid guest,DateOnly date,CancellationToken ct)=>Task.FromResult(attempts.SingleOrDefault(x=>x.Game==game&&x.GuestId==guest&&x.Date==date));
        public async Task<DailyGameChallenge> GetOrCreateChallengeAsync(string game,DateOnly date,Func<Task<string>> create,CancellationToken ct) { var value=Challenges.SingleOrDefault(x=>x.Game==game&&x.Date==date);if(value is not null)return value;value=new(){Id=Challenges.Count+1,Game=game,Date=date,DefinitionJson=await create()};Challenges.Add(value);return value; }
        public void Add(DailyGameAttempt attempt)=>attempts.Add(attempt);public Task SaveAsync(CancellationToken ct)=>Task.CompletedTask;
    }
}
