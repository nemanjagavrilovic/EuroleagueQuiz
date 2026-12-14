using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using Microsoft.Extensions.Caching.Memory;
namespace EuroleagueQuiz.Application.Services;

public sealed class PlayerPopularityService(IPlayerPopularityRepository repository, TimeProvider clock, IMemoryCache cache)
{
    public Task RecordAsync(IReadOnlyList<PlayerGuessEvent> events, CancellationToken ct) => repository.RecordAsync(events,ct);
    public Task<PlayerPopularityPage> GetAsync(string period, int page, CancellationToken ct)
    {
        period = (period ?? "").Trim().ToLowerInvariant();
        if (period is not ("today" or "week" or "month" or "all-time")) throw new ArgumentException("Unknown period.");
        if (page is < 1 or > 1000000) throw new ArgumentException("Invalid page.");
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        DateOnly? from = period switch {
            "today" => today,
            "week" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            "month" => new DateOnly(today.Year,today.Month,1),
            _ => null
        };
        var key = $"player-popularity:{today:yyyy-MM-dd}:{period}:{page}";
        if (cache.TryGetValue<PlayerPopularityPage>(key, out var cached)) return Task.FromResult(cached!);
        return ReadAsync();
        async Task<PlayerPopularityPage> ReadAsync()
        {
            var result = await repository.GetAsync(period, from, today, page, ct);
            cache.Set(key, result, TimeSpan.FromSeconds(60));
            return result;
        }
    }
}
