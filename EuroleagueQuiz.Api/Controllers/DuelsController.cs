using System.Security.Claims;
using EuroleagueQuiz.Api.Duels;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
namespace EuroleagueQuiz.Api.Controllers;
[ApiController, Authorize, Route("api/duels")]
[EnableRateLimiting("Duels")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DuelsController(DuelService service, DuelLive live, ILogger<DuelsController> logger) : ControllerBase
{
    [HttpGet("health"), AllowAnonymous, DisableRateLimiting]
    public IActionResult Health() => Ok(new { instanceId = live.InstanceId });
    private Guid Actor => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    [HttpPost, EnableRateLimiting("DuelCreate")] public Task<IActionResult> Create(CreateDuelRequest request, CancellationToken ct) => Run(() => service.CreateAsync(Actor, request, ct));
    [HttpGet("history")] public Task<IActionResult> History(int page = 1, CancellationToken ct = default) => Run(() => service.HistoryAsync(Actor, page, ct));
    [HttpGet("history/page")] public Task<IActionResult> HistoryPage(int page = 1, CancellationToken ct = default) => Run(() => service.HistoryPageAsync(Actor, page, ct));
    [HttpGet("{id:guid}")] public Task<IActionResult> Get(Guid id, CancellationToken ct) => Run(() => service.GetAsync(Actor, id, ct));
    [HttpPost("{id:guid}/commands")] public Task<IActionResult> Command(Guid id, DuelCommand command, CancellationToken ct) => Run(() => service.CommandAsync(Actor, id, command, ct));
    private async Task<IActionResult> Run<T>(Func<Task<T>> action)
    {
        try { return Ok(await action()); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { live.Unhealthy(); logger.LogError(ex, "Duel request failed."); return StatusCode(503, new { message = "Duels are temporarily unavailable. Please try again shortly." }); }
    }
}
