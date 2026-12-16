using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace EuroleagueQuiz.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IPlayerService, PlayerService>();
        services.AddMemoryCache();
        services.AddScoped<PlayerGuessCollector>();
        services.AddScoped<IPlayerGuessCollector>(sp => sp.GetRequiredService<PlayerGuessCollector>());
        services.AddScoped<PlayerPopularityService>();
        services.AddScoped<ITeamService, TeamService>();
        services.AddScoped<ISeasonService, SeasonService>();
        services.AddScoped<GridService>();
        services.AddScoped<IGridService>(sp=>sp.GetRequiredService<GridService>());
        services.AddScoped<DuelService>();
        services.AddScoped<IDailyGridService, DailyGridService>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ITeamHistoryGameService, TeamHistoryGameService>();
        services.AddScoped<IDailyTeamHistoryService, DailyTeamHistoryService>();
        services.AddScoped<ICareerGamesService, CareerGamesService>();
        services.AddScoped<IDailyMissingClubService, DailyMissingClubService>();
        services.AddScoped<IDailyCareerOrderService, DailyCareerOrderService>();
        services.AddScoped<IDailyMysteryPlayerService, DailyMysteryPlayerService>();
        services.AddScoped<IFivePlayerGameService, FivePlayerGameService>();
        services.AddScoped<IDailyFivePlayerService, DailyFivePlayerService>();
        services.AddScoped<HigherLowerService>();
        services.AddSingleton<HigherLowerPracticeStore>();
        services.AddScoped<PlayerStatisticsImportService>();
        services.AddScoped<IContactService, ContactService>();
        services.AddScoped<ILeaderboardService, LeaderboardService>();
        services.AddScoped<ILeagueService, LeagueService>();
        services.AddScoped<AdminLeagueService>();
        return services;
    }
}
