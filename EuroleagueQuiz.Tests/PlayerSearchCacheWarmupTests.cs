using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Caching;
using EuroleagueQuiz.Infrastructure.Repositories;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EuroleagueQuiz.Tests;

public sealed class PlayerSearchCacheWarmupTests
{
    [Fact]
    public async Task Startup_waits_for_warmup_and_disposes_its_scope()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var warmup = new Warmup(_ => completion.Task);
        await using var provider = Provider(warmup);
        using var service = Service(provider);
        var start = service.StartAsync(default);
        Assert.Equal(1, warmup.Calls);
        Assert.False(start.IsCompleted);
        Assert.False(warmup.Disposed);
        completion.SetResult(); await start;
        Assert.True(warmup.Disposed);
    }

    [Fact]
    public async Task Database_failure_does_not_prevent_startup()
    {
        var warmup = new Warmup(_ => throw new InvalidOperationException("Database unavailable"));
        await using var provider = Provider(warmup);
        using var service = Service(provider);
        await service.StartAsync(default);
        Assert.True(warmup.Disposed);
    }

    [Fact]
    public async Task Warmup_timeout_does_not_prevent_startup()
    {
        var warmup = new Warmup(_ => throw new OperationCanceledException());
        await using var provider = Provider(warmup);
        using var service = Service(provider);
        await service.StartAsync(default);
        Assert.True(warmup.Disposed);
    }

    [Fact]
    public async Task Host_shutdown_cancellation_is_propagated()
    {
        var warmup = new Warmup(token => { token.ThrowIfCancellationRequested(); return Task.CompletedTask; });
        await using var provider = Provider(warmup);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        using var service = Service(provider);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.StartAsync(cancellation.Token));
        Assert.True(warmup.Disposed);
    }

    [Fact]
    public async Task Warmup_and_search_reuse_existing_shared_index_without_touching_database()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var player = new Player("1", "Nikola Mirotić");
        var index = new PlayerNameSearchIndex([player]);
        cache.Set("player-name-search:v1", index);
        // A null context would fail if either path tried another database load.
        var repository = new PlayerRepository(null!, cache);
        await repository.WarmAsync(default);
        Assert.Same(player, Assert.Single(await repository.SearchAsync("Mirotic", 10, default)));
        Assert.Same(index, cache.Get<PlayerNameSearchIndex>("player-name-search:v1"));
    }

    private static ServiceProvider Provider(Warmup warmup) => new ServiceCollection()
        .AddScoped<IPlayerSearchCacheWarmup>(_ => warmup).BuildServiceProvider();
    private static PlayerSearchCacheWarmup Service(ServiceProvider provider) => new(
        provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PlayerSearchCacheWarmup>.Instance);

    private sealed class Warmup(Func<CancellationToken, Task> run) : IPlayerSearchCacheWarmup, IDisposable
    {
        public int Calls { get; private set; }
        public bool Disposed { get; private set; }
        public Task WarmAsync(CancellationToken token) { Calls++; return run(token); }
        public Task RefreshAsync(CancellationToken token) => run(token);
        public void Dispose() => Disposed = true;
    }
}
