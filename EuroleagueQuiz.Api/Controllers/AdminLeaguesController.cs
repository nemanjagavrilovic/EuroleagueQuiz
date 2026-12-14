using System.Security.Claims;
using EuroleagueQuiz.Api.Auditing;
using EuroleagueQuiz.Api.RateLimiting;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
namespace EuroleagueQuiz.Api.Controllers;
[ApiController]
[Route("api/admin/leagues")]
[Authorize(Roles=AppRoles.Admin)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AdminLeaguesController(AdminLeagueService service,IAuditLogWriter audit):ControllerBase
{
    private Guid UserId=>Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:Guid.Empty;
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery]string? search=null,[FromQuery]int page=1,CancellationToken ct=default)
    {
        try{return Ok(await service.GetAsync(UserId,search,page,ct));}
        catch(LeagueActionException e){return StatusCode(e.StatusCode,new{message=e.Message});}
        catch(ArgumentException e){return BadRequest(new{message=e.Message});}
    }
    [HttpDelete("{id:guid}")]
    [EnableRateLimiting(RateLimitPolicies.AdminAction)]
    public async Task<IActionResult> Delete(Guid id,CancellationToken ct)
    {
        try{
            await service.DeleteAsync(UserId,id,ct);
            await audit.WriteAsync("League.AdminDeleted",AuditResults.Success,"League",id.ToString(),actorUserId:UserId,cancellationToken:ct);
            return Ok(new{message="League deleted. Member accounts and global points are preserved."});
        }
        catch(LeagueActionException e){await audit.WriteAsync("League.AdminDeleted",AuditResults.Denied,"League",id.ToString(),new{statusCode=e.StatusCode},actorUserId:UserId,cancellationToken:ct);return StatusCode(e.StatusCode,new{message=e.Message});}
    }
}
