using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Memory;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Domain.Repositories;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EuroleagueQuiz.Infrastructure.Repositories;

public sealed class PlayerRepository : IPlayerRepository, IPlayerSearchCacheWarmup
{
    private readonly EuroleagueDbContext _db;
    private readonly IMemoryCache? _cache;
    private static readonly SemaphoreSlim SearchCatalogLock = new(1, 1);
    private const string SearchCatalogKey = "player-name-search:v1";
    public PlayerRepository(EuroleagueDbContext db, IMemoryCache? cache = null) { _db = db; _cache = cache; }

    public Task<Player?> GetByIdAsync(long id, CancellationToken cancellationToken) =>
        _db.Players.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<Player?> GetByExternalIdAsync(string externalId, CancellationToken cancellationToken) =>
        _db.Players.FirstOrDefaultAsync(x => x.ExternalId == externalId, cancellationToken);

    public async Task<IReadOnlyList<Player>> GetAllAsync(CancellationToken cancellationToken) =>
        await _db.Players.AsNoTracking().OrderBy(x => x.DisplayName).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Player>> SearchAsync(string term, int limit, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(term)) return [];
        var index = await GetSearchIndexAsync(cancellationToken, finishCancelledSearch: true);
        cancellationToken.ThrowIfCancellationRequested();
        return index.Search(term, limit);
    }

    public async Task WarmAsync(CancellationToken cancellationToken) =>
        _ = await GetSearchIndexAsync(cancellationToken, finishCancelledSearch: false);

    public async Task RefreshAsync(CancellationToken cancellationToken) =>
        _ = await GetSearchIndexAsync(cancellationToken, finishCancelledSearch: false, forceRefresh: true);

    private async Task<PlayerNameSearchIndex> GetSearchIndexAsync(CancellationToken cancellationToken, bool finishCancelledSearch, bool forceRefresh = false)
    {
        if (!forceRefresh && _cache is not null && _cache.TryGetValue<PlayerNameSearchIndex>(SearchCatalogKey, out var cached))
            return cached!;
        await SearchCatalogLock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _cache is not null && _cache.TryGetValue<PlayerNameSearchIndex>(SearchCatalogKey, out cached))
                return cached!;
            // Autocomplete may finish its bounded warm-up after the browser aborts.
            // Startup instead observes the host timeout/shutdown cancellation.
            using var warmup = finishCancelledSearch
                ? new CancellationTokenSource(TimeSpan.FromSeconds(10))
                : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            warmup.CancelAfter(TimeSpan.FromSeconds(10));
            var players = await _db.Players.AsNoTracking().ToListAsync(warmup.Token);
            var index = new PlayerNameSearchIndex(players);
            // Publish only the completed index. Keep the last good snapshot during
            // refreshes/outages instead of expiring it under active searches.
            _cache?.Set(SearchCatalogKey, index, new MemoryCacheEntryOptions { Priority = CacheItemPriority.NeverRemove });
            return index;
        }
        finally { SearchCatalogLock.Release(); }
    }

    public Task AddAsync(Player player, CancellationToken cancellationToken) => _db.Players.AddAsync(player, cancellationToken).AsTask();
}
