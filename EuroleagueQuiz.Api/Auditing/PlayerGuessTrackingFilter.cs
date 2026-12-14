using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
namespace EuroleagueQuiz.Api.Auditing;

public sealed class PlayerGuessTrackingFilter(PlayerGuessCollector collector, PlayerPopularityService service,
    ILogger<PlayerGuessTrackingFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await next();
        if (result.Exception is not null && !result.ExceptionHandled || result.Canceled || collector.Events.Count == 0) return;
        var status = (result.Result as ObjectResult)?.StatusCode ?? (result.Result as StatusCodeResult)?.StatusCode ?? 200;
        if (status is < 200 or >= 300) return;
        try { await service.RecordAsync(collector.Events, context.HttpContext.RequestAborted); }
        catch (Exception exception) { logger.LogWarning("Player selection statistics could not be saved ({FailureType}).", exception.GetType().Name); }
    }
}
