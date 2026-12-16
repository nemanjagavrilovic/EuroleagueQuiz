using EuroleagueQuiz.Api.Administration;
using EuroleagueQuiz.Api.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using EuroleagueQuiz.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EuroleagueQuiz.Api.Controllers;

[ApiController]
[Route("api/admin/audit-logs")]
[Authorize(Roles = AppRoles.Admin)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminAuditLogsController(AdminAuditLogService auditLogs, AdminCommunityReportService reports) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string? search,
        [FromQuery] string? action,
        [FromQuery] string? result,
        [FromQuery] string? actorType,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        try { return Ok(await auditLogs.GetPageAsync(search, action, result, actorType, fromUtc, toUtc, page, pageSize, cancellationToken)); }
        catch (ArgumentException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpGet("community-report")]
    [EnableRateLimiting(RateLimitPolicies.AdminAction)]
    public async Task<IActionResult> CommunityReport([FromQuery] int days = 30,CancellationToken cancellationToken = default)
    {
        try { return Ok(await reports.GetAsync(days,cancellationToken)); }
        catch (ArgumentException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpGet("guests-today")]
    public async Task<IActionResult> GuestsToday(CancellationToken cancellationToken) =>
        Ok(await auditLogs.GetGuestsTodayAsync(cancellationToken));

    [HttpGet("duel-activity")]
    public async Task<IActionResult> DuelActivity([FromQuery] DateTime? fromUtc, [FromQuery] DateTime? toUtc, CancellationToken cancellationToken)
    {
        try { return Ok(await auditLogs.GetDuelActivityAsync(fromUtc, toUtc, cancellationToken)); }
        catch (ArgumentException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpGet("guest-activity")]
    public async Task<IActionResult> GuestActivity(
        [FromQuery] DateTime? fromUtc, [FromQuery] DateTime? toUtc, CancellationToken cancellationToken)
    {
        try { return Ok(await auditLogs.GetGuestActivityAsync(fromUtc, toUtc, cancellationToken)); }
        catch (ArgumentException exception) { return BadRequest(new { message = exception.Message }); }
    }
}
