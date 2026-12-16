using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EuroleagueQuiz.Infrastructure.Caching;

public interface IPlayerSearchCacheWarmup
{
    Task WarmAsync(CancellationToken cancellationToken);
    Task RefreshAsync(CancellationToken cancellationToken);
}

// Startup warms the index before HTTP traffic. A single sequential background
// loop refreshes it in a new scope; no DbContext survives between iterations.
public sealed class PlayerSearchCacheWarmup(IServiceScopeFactory scopes, ILogger<PlayerSearchCacheWarmup> logger,
    TimeProvider? clock = null) : BackgroundService
{
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(refresh: false, cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(90), clock ?? TimeProvider.System);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await LoadAsync(refresh: true, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task LoadAsync(bool refresh, CancellationToken cancellationToken)
    {
        var elapsed = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var cache = scope.ServiceProvider.GetRequiredService<IPlayerSearchCacheWarmup>();
            if (refresh) await cache.RefreshAsync(timeout.Token);
            else await cache.WarmAsync(timeout.Token);
            if (refresh) logger.LogDebug("Player search cache refreshed in {ElapsedMs} ms.", elapsed.ElapsedMilliseconds);
            else logger.LogInformation("Player search cache warmed in {ElapsedMs} ms.", elapsed.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Player search cache {Operation} timed out. Any existing index is retained; background refresh will retry.", refresh ? "refresh" : "warm-up");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Player search cache {Operation} failed. Any existing index is retained; background refresh will retry.", refresh ? "refresh" : "warm-up");
        }
    }
}
