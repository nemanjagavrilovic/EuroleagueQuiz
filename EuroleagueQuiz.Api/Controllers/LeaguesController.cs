using System.Security.Claims;
using EuroleagueQuiz.Api.Auditing;
using EuroleagueQuiz.Api.RateLimiting;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EuroleagueQuiz.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/leagues")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LeaguesController(ILeagueService service, IAuditLogWriter audit) : ControllerBase
{
    private Guid UserId=>Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:Guid.Empty;
    [HttpGet]
    public Task<IActionResult> List([FromQuery]int page=1,CancellationToken ct=default)=>Execute(()=>service.ListAsync(UserId,page,ct),ct);
    [HttpGet("{id:guid}")]
    public Task<IActionResult> Get(Guid id,CancellationToken ct)=>Execute(()=>service.GetAsync(UserId,id,ct),ct);
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.LeagueWrite)]
    public Task<IActionResult> Create(CreateLeagueRequest request,CancellationToken ct)=>Execute(()=>service.CreateAsync(UserId,request,ct),ct,"League.Created",created:true);
    [HttpPost("{id:guid}/join")]
    [EnableRateLimiting(RateLimitPolicies.LeagueJoin)]
    public Task<IActionResult> Join(Guid id,JoinLeagueRequest request,CancellationToken ct)=>Execute(()=>service.JoinAsync(UserId,id,request,ct),ct,"League.Joined",id);
    [HttpPut("{id:guid}/owner")]
    [EnableRateLimiting(RateLimitPolicies.LeagueWrite)]
    public Task<IActionResult> TransferOwnership(Guid id, TransferLeagueOwnershipRequest request, CancellationToken ct)
        => Execute(() => service.TransferOwnershipAsync(UserId, id, request, ct), ct, "League.OwnershipTransferred", id,
            details: new { previousOwnerId = UserId, newOwnerId = request.NewOwnerId });
    [HttpPut("{id:guid}/name")]
    [EnableRateLimiting(RateLimitPolicies.LeagueWrite)]
    public Task<IActionResult> UpdateName(Guid id, UpdateLeagueNameRequest request, CancellationToken ct)
        => Execute(() => service.UpdateNameAsync(UserId, id, request, ct), ct, "League.Renamed", id);
    [HttpDelete("{id:guid}")]
    [EnableRateLimiting(RateLimitPolicies.LeagueWrite)]
    public Task<IActionResult> Delete(Guid id, CancellationToken ct) => Execute(async () => {
        await service.DeleteAsync(UserId, id, ct);
        return new { message = "League deleted." };
    }, ct, "League.Deleted", id);
    [HttpPost("{id:guid}/leave")]
    [EnableRateLimiting(RateLimitPolicies.LeagueWrite)]
    public Task<IActionResult> Leave(Guid id, CancellationToken ct) => Execute(async () => {
        await service.LeaveAsync(UserId, id, ct);
        return new { message = "You have left the league." };
    }, ct, "League.Left", id);
    [HttpPost("{id:guid}/access-code")]
    [EnableRateLimiting(RateLimitPolicies.LeagueWrite)]
    public Task<IActionResult> RotateCode(Guid id,CancellationToken ct)=>Execute(()=>service.RotateCodeAsync(UserId,id,ct),ct,"League.AccessCodeRotated",id);
    [HttpPut("{id:guid}/games")]
    [EnableRateLimiting(RateLimitPolicies.LeagueWrite)]
    public Task<IActionResult> UpdateGames(Guid id,UpdateLeagueGamesRequest request,CancellationToken ct)=>Execute(()=>service.UpdateGamesAsync(UserId,id,request,ct),ct,"League.GamesUpdated",id);
    [HttpGet("{id:guid}/members")]
    public Task<IActionResult> Members(Guid id,[FromQuery]int page=1,CancellationToken ct=default)=>Execute(()=>service.MembersAsync(UserId,id,page,ct),ct);
    [HttpDelete("{id:guid}/members/{memberId:guid}")]
    [EnableRateLimiting(RateLimitPolicies.LeagueWrite)]
    public Task<IActionResult> RemoveMember(Guid id, Guid memberId, CancellationToken ct) => Execute(async () => {
        await service.RemoveMemberAsync(UserId, id, memberId, ct);
        return new { message = "Member removed from this league." };
    }, ct, "League.MemberRemoved", id, details: new { memberId });
    [HttpGet("{id:guid}/leaderboard")]
    public Task<IActionResult> Leaderboard(Guid id,[FromQuery]string period="today",[FromQuery]string game="all",[FromQuery]int page=1,CancellationToken ct=default)
        =>Execute(()=>service.LeaderboardAsync(UserId,id,period,game,page,ct),ct);
    private async Task<IActionResult> Execute<T>(Func<Task<T>> operation,CancellationToken ct,string? action=null,Guid? id=null,bool created=false,object? details=null)
    {
        try
        {
            var data=await operation();
            if(action is not null)
            {
                var leagueId=id??(data as LeagueAccessDto)?.League.Id;
                // Never log request/response bodies: access codes and hashes must stay out of audit history.
                await audit.WriteAsync(action,AuditResults.Success,"League",leagueId?.ToString(),details:details,cancellationToken:ct);
            }
            return created?StatusCode(201,data):Ok(data);
        }
        catch(LeagueActionException e)
        {
            if(action is not null)await audit.WriteAsync(action,AuditResults.Denied,"League",id?.ToString(),new{statusCode=e.StatusCode},cancellationToken:ct);
            return StatusCode(e.StatusCode,new{message=e.Message});
        }
        catch(ArgumentException e){return BadRequest(new{message=e.Message});}
    }
}
