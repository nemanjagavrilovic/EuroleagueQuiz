using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Caching;
using EuroleagueQuiz.Infrastructure.Repositories;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EuroleagueQuiz.Tests;

public sealed class PlayerSearchCacheRefreshTests
{
    private const string Key = "player-name-search:v1";
    private static PlayerNameSearchIndex Index(string name) => new([new Player(name, name)]);

    [Fact]
    public async Task Searches_keep_old_index_until_background_refresh_publishes_new_one()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var old = Index("Old Player"); var replacement = Index("New Player");
        var started = Signal(); var release = Signal(); var published = Signal();
        var loader = new Loader(_ => { cache.Set(Key, old); return Task.CompletedTask; }, async token =>
        {
            started.TrySetResult(); await release.Task.WaitAsync(token);
            cache.Set(Key, replacement); published.TrySetResult();
        });
        await using var provider = Provider(loader);
        var clock = new Clock(); using var service = Service(provider, clock);
        await service.StartAsync(default);
        Assert.Equal(TimeSpan.FromSeconds(90), clock.Period);
        clock.Tick(); await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var repository = new PlayerRepository(null!, cache);
        Assert.Equal("Old Player", Assert.Single(await repository.SearchAsync("Player", 10, default)).DisplayName);
        release.SetResult(); await published.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("New Player", Assert.Single(await repository.SearchAsync("Player", 10, default)).DisplayName);
        await service.StopAsync(default);
        Assert.True(clock.Disposed);
    }

    [Fact]
    public async Task Failed_refresh_keeps_previous_index_and_next_tick_retries()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var old = Index("Old Player"); var replacement = Index("New Player");
        var failed = Signal(); var succeeded = Signal(); var attempts = 0;
        var loader = new Loader(_ => { cache.Set(Key, old); return Task.CompletedTask; }, _ =>
        {
            if (++attempts == 1) { failed.TrySetResult(); throw new InvalidOperationException("Database unavailable"); }
            cache.Set(Key, replacement); succeeded.TrySetResult(); return Task.CompletedTask;
        });
        await using var provider = Provider(loader);
        var clock = new Clock(); using var service = Service(provider, clock);
        await service.StartAsync(default);
        clock.Tick(); await failed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Same(old, cache.Get<PlayerNameSearchIndex>(Key));
        clock.Tick(); await succeeded.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, attempts); Assert.Same(replacement, cache.Get<PlayerNameSearchIndex>(Key));
        await service.StopAsync(default);
    }

    [Fact]
    public async Task Refreshes_do_not_overlap_and_shutdown_cancels_pending_load()
    {
        var started = Signal(); var cancelled = Signal(); var calls = 0;
        var loader = new Loader(_ => Task.CompletedTask, async token =>
        {
            Interlocked.Increment(ref calls); started.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            finally { cancelled.TrySetResult(); }
        });
        await using var provider = Provider(loader);
        var clock = new Clock(); using var service = Service(provider, clock);
        await service.StartAsync(default);
        clock.Tick(); await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        clock.Tick(); clock.Tick();
        Assert.Equal(1, calls);
        await service.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(cancelled.Task.IsCompleted); Assert.True(clock.Disposed);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Repository_forces_reload_but_does_not_discard_index_when_database_fails()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions()); var old = Index("Old Player"); cache.Set(Key, old);
        var repository = new PlayerRepository(null!, cache);
        // This fails if a forced refresh incorrectly returns the existing entry;
        // the null context deliberately represents an unavailable loader here.
        await Assert.ThrowsAsync<NullReferenceException>(() => repository.RefreshAsync(default));
        Assert.Same(old, cache.Get<PlayerNameSearchIndex>(Key));
        Assert.Single(await repository.SearchAsync("Old", 10, default));
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static ServiceProvider Provider(Loader loader) => new ServiceCollection()
        .AddScoped<IPlayerSearchCacheWarmup>(_ => loader).BuildServiceProvider();
    private static PlayerSearchCacheWarmup Service(ServiceProvider provider, TimeProvider clock) => new(
        provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PlayerSearchCacheWarmup>.Instance, clock);
    private sealed class Loader(Func<CancellationToken, Task> warm, Func<CancellationToken, Task> refresh) : IPlayerSearchCacheWarmup
    {
        public Task WarmAsync(CancellationToken token) => warm(token);
        public Task RefreshAsync(CancellationToken token) => refresh(token);
    }
    private sealed class Clock : TimeProvider
    {
        private ManualTimer? timer;
        public TimeSpan Period { get; private set; }
        public bool Disposed => timer?.Disposed == true;
        public void Tick() => timer!.Tick();
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Period = period; return timer = new ManualTimer(callback, state);
        }
        private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
        {
            public bool Disposed { get; private set; }
            public void Tick() { if (!Disposed) callback(state); }
            public bool Change(TimeSpan dueTime, TimeSpan period) => !Disposed;
            public void Dispose() => Disposed = true;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
