using EuroleagueQuiz.Api.Auditing;
using EuroleagueQuiz.Api.Controllers;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
namespace EuroleagueQuiz.Tests;

public sealed class PlayerPopularityTests
{
    [Theory]
    [InlineData("today",15)]
    [InlineData("week",14)]
    [InlineData("month",1)]
    [InlineData("all-time",0)]
    public async Task Public_periods_use_utc_and_cache_results(string period,int day)
    {
        using var cache=new MemoryCache(new MemoryCacheOptions());var repo=new FakeRepository();var service=new PlayerPopularityService(repo,new Clock(),cache);
        await service.GetAsync(period,1,default);await service.GetAsync(period,1,default);
        Assert.Equal(day==0?(DateOnly?)null:new DateOnly(2026,12,day),repo.From);
        Assert.Equal(new DateOnly(2026,12,15),repo.To);Assert.Equal(1,repo.Reads);
    }
    [Fact]
    public async Task Invalid_public_filters_are_rejected_before_querying()
    {
        using var cache=new MemoryCache(new MemoryCacheOptions());var repo=new FakeRepository();var service=new PlayerPopularityService(repo,new Clock(),cache);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.GetAsync("other",1,default));
        await Assert.ThrowsAsync<ArgumentException>(()=>service.GetAsync("week",0,default));Assert.Equal(0,repo.Reads);
        Assert.IsType<BadRequestObjectResult>(await new PlayerPopularityController(service).Get("wrong",1,default));
    }
    [Fact]
    public void Collector_reuses_daily_command_ids_and_stores_no_actor_identity()
    {
        var collector=new PlayerGuessCollector(new Clock());var command=Guid.NewGuid();
        collector.Add("grid",1,command);collector.Add("grid",1,command);collector.Add("grid",0);collector.Add("other",2);
        var row=Assert.Single(collector.Events);Assert.Equal(DateTimeKind.Utc,row.OccurredAtUtc.Kind);
        Assert.Equal(new[]{"Game","Id","OccurredAtUtc","PlayerId"},typeof(PlayerGuessEvent).GetProperties().Select(p=>p.Name).OrderBy(x=>x));
    }
    [Theory]
    [InlineData(200,false,1)]
    [InlineData(400,false,0)]
    [InlineData(500,false,0)]
    [InlineData(200,true,1)]
    public async Task Filter_flushes_only_after_success_and_stats_failure_never_breaks_the_game(int status,bool fail,int expectedCalls)
    {
        using var cache=new MemoryCache(new MemoryCacheOptions());var repo=new FakeRepository{Fail=fail};var collector=new PlayerGuessCollector(new Clock());
        var filter=new PlayerGuessTrackingFilter(collector,new PlayerPopularityService(repo,new Clock(),cache),NullLogger<PlayerGuessTrackingFilter>.Instance);
        var context=new ActionContext(new DefaultHttpContext(),new RouteData(),new ActionDescriptor());
        var executing=new ActionExecutingContext(context,[],new Dictionary<string,object?>(),new object());
        await filter.OnActionExecutionAsync(executing,()=>{
            collector.Add("grid",123);return Task.FromResult(new ActionExecutedContext(context,[],executing.Controller){Result=new ObjectResult(new{}){StatusCode=status}});
        });
        Assert.Equal(expectedCalls,repo.Writes);
    }
    private sealed class Clock:TimeProvider {public override DateTimeOffset GetUtcNow()=>new(2026,12,15,12,0,0,TimeSpan.Zero);}
    private sealed class FakeRepository:IPlayerPopularityRepository
    {
        public int Reads,Writes;public DateOnly? From;public DateOnly To;public bool Fail;
        public Task RecordAsync(IReadOnlyList<PlayerGuessEvent> events,CancellationToken ct){Writes++;return Fail?Task.FromException(new InvalidOperationException("offline")):Task.CompletedTask;}
        public Task<PlayerPopularityPage> GetAsync(string period,DateOnly? from,DateOnly to,int page,CancellationToken ct){Reads++;From=from;To=to;return Task.FromResult(new PlayerPopularityPage(period,from,to,null,0,0,1,1,[]));}
    }
}
