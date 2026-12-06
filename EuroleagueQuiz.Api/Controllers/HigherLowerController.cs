using System.Security.Claims;
using EuroleagueQuiz.Api.Authentication;
using EuroleagueQuiz.Api.Auditing;
using EuroleagueQuiz.Api.RateLimiting;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
namespace EuroleagueQuiz.Api.Controllers;

[ApiController, Route("api/higher-lower")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HigherLowerController(HigherLowerService game, PracticeGameAuditor audit) : ControllerBase
{
    [HttpPost("daily/start")]
    public Task<IActionResult> Start([FromQuery] bool ranked, CancellationToken ct) => Daily(ranked,null,ct);
    [HttpPost("daily/command")]
    public Task<IActionResult> Command(HigherLowerCommand request,[FromQuery] bool ranked,CancellationToken ct) => Daily(ranked,request,ct);
    private async Task<IActionResult> Daily(bool ranked,HigherLowerCommand? request,CancellationToken ct)
    {
        if (!DailyIdentityResolver.TryResolve(HttpContext,ranked,out var identity,out var error)) return error!;
        return await Execute(() => game.DailyAsync(identity,request,ct));
    }
    [Authorize, HttpPost("practice/start")]
    public Task<IActionResult> PracticeStart(CancellationToken ct) => Practice(null,null,ct);
    [Authorize, HttpPost("practice/{session:guid}/resume")]
    public Task<IActionResult> PracticeResume(Guid session,CancellationToken ct) => Practice(session,null,ct);
    [Authorize, HttpPost("practice/{session:guid}/command")]
    public Task<IActionResult> PracticeCommand(Guid session,HigherLowerCommand request,CancellationToken ct) => Practice(session,request,ct);
    private Task<IActionResult> Practice(Guid? session,HigherLowerCommand? request,CancellationToken ct) => Execute(async () =>
    {
        var result = await game.PracticeAsync(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),session,request,ct);
        await audit.StartAsync(HttpContext,HigherLowerRules.Game,result.SessionId);
        await audit.CompleteAsync(HttpContext,HigherLowerRules.Game,result.SessionId,result.Completed);
        return result;
    });
    private async Task<IActionResult> Execute(Func<Task<HigherLowerDto>> action)
    {
        try { return Ok(await action()); }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
        catch (InvalidOperationException) { return StatusCode(503,new { message = "Higher or Lower is not ready. Import last season's player statistics first." }); }
    }
}

[ApiController, Authorize(Roles = "Admin"), Route("api/admin/statistics")]
public sealed class StatisticsImportController(PlayerStatisticsImportService service, AuditLogWriter audit) : ControllerBase
{
    [HttpPost("seasons/{season:int}"), EnableRateLimiting(RateLimitPolicies.Import), RequestSizeLimit(20_000_000)]
    public async Task<IActionResult> Import(int season,IFormFile file,CancellationToken ct)
    {
        if (file.Length is 0 or > 20_000_000) return BadRequest(new { message = "Choose a CSV under 20 MB." });
        try
        {
            await using var stream = file.OpenReadStream();
            var count = await service.ImportAsync(stream,season,ct);
            await audit.WriteAsync("Statistics.SeasonImported", "Success", "PlayerSeasonStatistics", season.ToString(), new { playersImported = count }, cancellationToken: ct);
            return Ok(new { season, playersImported = count });
        }
        catch (ArgumentException e) { return BadRequest(new { message = e.Message }); }
        catch (Microsoft.VisualBasic.FileIO.MalformedLineException) { return BadRequest(new { message = "Malformed CSV row. No statistics were imported." }); }
    }
}
