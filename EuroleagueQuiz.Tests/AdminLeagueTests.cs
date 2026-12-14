using System.Security.Claims;
using EuroleagueQuiz.Api.Auditing;
using EuroleagueQuiz.Api.Controllers;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
namespace EuroleagueQuiz.Tests;

public sealed class AdminLeagueTests
{
    private static readonly Guid Admin=Guid.NewGuid();
    [Fact]
    public async Task Nonadmins_cannot_read_counts_or_delete_leagues()
    {
        var repo=new Repository{Admin=false};var service=new AdminLeagueService(repo);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.GetAsync(Admin,"",1,default))).StatusCode);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.DeleteAsync(Admin,Guid.NewGuid(),default))).StatusCode);
        Assert.Equal(0,repo.Reads);Assert.Equal(0,repo.Deletes);
        Assert.Equal(AppRoles.Admin,Assert.Single(typeof(AdminLeaguesController).GetCustomAttributes(typeof(AuthorizeAttribute),true).Cast<AuthorizeAttribute>()).Roles);
    }
    [Fact]
    public async Task Admin_counts_search_and_pagination_are_passed_through_service()
    {
        var repo=new Repository();var service=new AdminLeagueService(repo);
        var result=await service.GetAsync(Admin,"  Hoop  ",2,default);
        Assert.Equal("Hoop",repo.Search);Assert.Equal(2,repo.Page);Assert.Equal(12,result.TotalLeagues);
        Assert.Equal(20,result.UniqueMembers);Assert.Equal(30,result.Memberships);Assert.Equal(2,result.DeletedOwnerLeagues);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.GetAsync(Admin,new string('a',101),1,default));
        await Assert.ThrowsAsync<ArgumentException>(()=>service.GetAsync(Admin,"",0,default));Assert.Equal(1,repo.Reads);
    }
    [Theory]
    [InlineData(LeagueWriteResult.Forbidden,403)]
    [InlineData(LeagueWriteResult.NotFound,404)]
    public async Task Delete_rechecks_permissions_and_handles_missing_leagues(LeagueWriteResult result,int status)
    {
        var service=new AdminLeagueService(new Repository{DeleteResult=result});
        Assert.Equal(status,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.DeleteAsync(Admin,Guid.NewGuid(),default))).StatusCode);
    }
    [Fact]
    public async Task Admin_deletion_is_audited_with_target_league_and_actor()
    {
        var repo=new Repository();var audit=new Audit();var id=Guid.NewGuid();
        var controller=new AdminLeaguesController(new AdminLeagueService(repo),audit)
        {ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Admin.ToString()),new Claim(ClaimTypes.Role,AppRoles.Admin)],"test"))}}};
        Assert.IsType<OkObjectResult>(await controller.Delete(id,default));
        Assert.Equal(1,repo.Deletes);Assert.Equal(id,repo.DeletedId);Assert.Equal("League.AdminDeleted",audit.Action);Assert.Equal(id.ToString(),audit.Id);Assert.Equal(Admin,audit.Actor);
        repo.Admin=false;
        Assert.Equal(403,Assert.IsType<ObjectResult>(await controller.Delete(id,default)).StatusCode);Assert.Equal(1,repo.Deletes);
    }
    private sealed class Repository:IAdminLeagueRepository
    {
        public bool Admin=true;public int Reads,Deletes,Page;public string Search="";public Guid DeletedId;public LeagueWriteResult DeleteResult=LeagueWriteResult.Applied;
        public Task<bool> IsActiveAdminAsync(Guid id,CancellationToken ct)=>Task.FromResult(Admin);
        public Task<AdminLeaguePageDto> GetAsync(string search,int page,CancellationToken ct){Reads++;Search=search;Page=page;return Task.FromResult(new AdminLeaguePageDto([],page,3,12,12,20,30,2));}
        public Task<LeagueWriteResult> DeleteAsync(Guid adminId,Guid leagueId,CancellationToken ct){Deletes++;DeletedId=leagueId;return Task.FromResult(DeleteResult);}
    }
    private sealed class Audit:IAuditLogWriter
    {
        public string? Action,Id;public Guid? Actor;
        public Task WriteAsync(string action,string result,string? entityType=null,string? entityId=null,object? details=null,Guid? actorUserId=null,string? actorType=null,CancellationToken cancellationToken=default){Action=action;Id=entityId;Actor=actorUserId;return Task.CompletedTask;}
    }
}
