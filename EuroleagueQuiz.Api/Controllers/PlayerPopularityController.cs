using EuroleagueQuiz.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace EuroleagueQuiz.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/players/popular")]
[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class PlayerPopularityController(PlayerPopularityService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string period="week", [FromQuery] int page=1, CancellationToken ct=default)
    {
        try { return Ok(await service.GetAsync(period,page,ct)); }
        catch (ArgumentException exception) { return BadRequest(new { message=exception.Message }); }
    }
}
