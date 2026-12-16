using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Repositories;
namespace EuroleagueQuiz.Api.Duels;
public sealed class DuelWorker(IServiceScopeFactory scopes, DuelLive live, TimeProvider time, ILogger<DuelWorker> logger, IConfiguration configuration, IHttpClientFactory clients) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var last = time.GetUtcNow(); var logged = false; var failures = 0; var publicAvailable = true;
        var healthUrl = configuration["Duels:PublicHealthUrl"];
        var nextProbe = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // A suspended/stalled server cannot retroactively hand out player penalties.
                if (time.GetUtcNow() - last > TimeSpan.FromSeconds(10)) live.Unhealthy();
                if (!string.IsNullOrWhiteSpace(healthUrl) && time.GetUtcNow() >= nextProbe)
                {
                    nextProbe = time.GetUtcNow().AddSeconds(5);
                    try
                    {
                        using var response = await clients.CreateClient("DuelHealth").GetAsync(healthUrl, stoppingToken);
                        response.EnsureSuccessStatusCode();
                        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>(stoppingToken);
                        if (body?.GetValueOrDefault("instanceId") != live.InstanceId) throw new InvalidOperationException("The public URL reaches another API instance.");
                        failures = 0; publicAvailable = true;
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                    catch (Exception) { if (++failures >= 2) { publicAvailable = false; live.Unhealthy(); } }
                }
                using var scope = scopes.CreateScope(); var repo = scope.ServiceProvider.GetRequiredService<IDuelRepository>();
                var ids = await repo.DueAsync(time.GetUtcNow().UtcDateTime, live.InstanceId, stoppingToken);
                foreach (var id in ids)
                {
                    using var actionScope = scopes.CreateScope();
                    await actionScope.ServiceProvider.GetRequiredService<DuelService>().TickAsync(id, stoppingToken);
                }
                if (publicAvailable) live.Healthy(); logged = false; last = time.GetUtcNow();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { live.Unhealthy(); if (!logged) logger.LogError(ex, "Duel processing unavailable. Apply the reviewed GridDuels migration manually if the tables are missing. Active matches will be interrupted on recovery."); logged = true; }
            await Task.Delay(TimeSpan.FromSeconds(logged ? 5 : 1), stoppingToken);
        }
    }
}
