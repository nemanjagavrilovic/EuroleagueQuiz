using System.Collections.Concurrent;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Repositories;

namespace EuroleagueQuiz.Application.Services;

public sealed class CareerGamesService : ICareerGamesService
{
    private readonly IPlayerGuessCollector? _guesses;
    private readonly IPlayerTeamSeasonRepository _relationships;
    private static readonly SemaphoreSlim CatalogLock = new(1, 1);
    private static IReadOnlyList<PlayerCareer>? Catalog;
    private static readonly ConcurrentDictionary<Guid, MissingClubState> MissingRounds = new();
    private static readonly ConcurrentDictionary<Guid, CareerOrderState> OrderRounds = new();
    private static readonly ConcurrentDictionary<Guid, MysteryState> MysteryRounds = new();

    public CareerGamesService(IPlayerTeamSeasonRepository relationships, IPlayerGuessCollector? guesses = null) { _relationships = relationships; _guesses = guesses; }

    public async Task<MissingClubRoundDto> StartMissingClubAsync(CancellationToken cancellationToken)
    {
        var challenge = await CreateMissingClubChallengeAsync(cancellationToken);
        var state = new MissingClubState(Guid.NewGuid(), challenge.Player, challenge.KnownTeams, challenge.Options, challenge.CorrectTeam);
        MissingRounds[state.Id] = state;
        return ToDto(state);
    }

    public async Task<MissingClubChallengeDto> CreateMissingClubChallengeAsync(CancellationToken cancellationToken)
    {
        var catalog = await GetCatalogAsync(cancellationToken);
        var allTeams = catalog.SelectMany(x => x.Teams).Select(x => x.Team).DistinctBy(x => x.Id).ToList();
        // Every distractor must be outside the player's complete career, not just
        // the four chosen clubs, so there is exactly one correct option.
        var candidates = catalog.Where(x => x.Teams.Count >= 4 && allTeams.Count - x.Teams.Count >= 3).ToList();
        EnsureCandidates(candidates);
        var career = candidates[Random.Shared.Next(candidates.Count)];
        var selected = career.Teams.OrderBy(_ => Random.Shared.Next()).Take(4).ToList();
        var missing = selected[3].Team;
        var careerTeamIds = career.Teams.Select(x => x.Team.Id).ToHashSet();
        var options = allTeams
            .Where(x => !careerTeamIds.Contains(x.Id))
            .OrderBy(_ => Random.Shared.Next())
            .Take(3).Append(missing).OrderBy(_ => Random.Shared.Next()).ToList();
        return new(career.Player, selected.Take(3).Select(x => x.Team).ToList(), options, missing);
    }

    public Task<MissingClubRoundDto> GuessMissingClubAsync(MissingClubGuessRequest request, CancellationToken cancellationToken)
    {
        if (!MissingRounds.TryGetValue(request.RoundId, out var state)) throw new KeyNotFoundException("The round was not found.");
        if (!state.Completed)
        {
            state.Completed = true;
            state.Correct = !request.Skip && request.TeamId == state.CorrectTeam.Id;
        }
        return Task.FromResult(ToDto(state));
    }

    public async Task<CareerOrderRoundDto> StartCareerOrderAsync(CancellationToken cancellationToken)
    {
        var challenge = await CreateCareerOrderChallengeAsync(cancellationToken);
        var state = new CareerOrderState(Guid.NewGuid(), challenge.Player, challenge.Clubs, challenge.CorrectOrder);
        OrderRounds[state.Id] = state;
        return ToDto(state);
    }

    public async Task<CareerOrderChallengeDto> CreateCareerOrderChallengeAsync(CancellationToken cancellationToken)
    {
        var candidates = (await GetCatalogAsync(cancellationToken))
            .Where(x => x.OrderWindows.Count > 0).ToList();
        EnsureCandidates(candidates);
        var career = candidates[Random.Shared.Next(candidates.Count)];
        var correct = career.OrderWindows[Random.Shared.Next(career.OrderWindows.Count)];
        var selected = correct.OrderBy(_ => Random.Shared.Next()).ToList();
        if (selected.Select(x => x.Id).SequenceEqual(correct.Select(x => x.Id))) selected.Reverse();
        return new(career.Player, selected, correct, CareerOrderRules.CurrentVersion);
    }

    public Task<CareerOrderRoundDto> GuessCareerOrderAsync(CareerOrderGuessRequest request, CancellationToken cancellationToken)
    {
        if (!OrderRounds.TryGetValue(request.RoundId, out var state)) throw new KeyNotFoundException("The round was not found.");
        if (!state.Completed)
        {
            if (request.TeamIds.Count != 4 || request.TeamIds.Distinct().Count() != 4 ||
                !request.TeamIds.ToHashSet().SetEquals(state.Clubs.Select(x => x.Id)))
                throw new ArgumentException("Submit each of the four offered clubs exactly once.");
            state.Completed = true;
            state.Correct = request.TeamIds.SequenceEqual(state.CorrectOrder.Select(x => x.Id));
        }
        return Task.FromResult(ToDto(state));
    }

    public async Task<MysteryPlayerRoundDto> StartMysteryPlayerAsync(CancellationToken cancellationToken)
    {
        var challenge = await CreateMysteryPlayerChallengeAsync(cancellationToken);
        var state = new MysteryState(Guid.NewGuid(), challenge.Player, challenge.Clues);
        MysteryRounds[state.Id] = state;
        return ToDto(state);
    }

    public async Task<MysteryPlayerChallengeDto> CreateMysteryPlayerChallengeAsync(CancellationToken cancellationToken)
    {
        var catalog = await GetCatalogAsync(cancellationToken);
        var candidates = catalog.Where(x => x.Teams.Count >= 3 && !string.IsNullOrWhiteSpace(x.Player.DisplayName)).ToList();
        EnsureCandidates(candidates);
        var career = candidates[Random.Shared.Next(candidates.Count)];
        var clubPopularity = catalog.SelectMany(x => x.Teams)
            .GroupBy(x => x.Team.Id).ToDictionary(x => x.Key, x => x.Count());
        var clubs = career.Teams.OrderByDescending(x => clubPopularity[x.Team.Id])
            .ThenByDescending(x => x.EndYear)
            .Take(3).Select(x => x.Team).ToList();
        return new(career.Player, MysteryPlayerClues.Create(career.Player, clubs));
    }

    public Task<MysteryPlayerRoundDto> GuessMysteryPlayerAsync(MysteryPlayerGuessRequest request, CancellationToken cancellationToken)
    {
        if (!MysteryRounds.TryGetValue(request.RoundId, out var state)) throw new KeyNotFoundException("The round was not found.");
        if (!state.Completed)
        {
            if (!request.Skip && request.PlayerId is long selected) _guesses?.Add("mystery-player", selected);
            if (!request.Skip && request.PlayerId == state.Player.Id)
            {
                state.Completed = true;
                state.Correct = true;
            }
            else if (state.RevealedClueCount < state.Clues.Count)
            {
                state.RevealedClueCount++;
            }
            else
            {
                state.Completed = true;
                state.Correct = false;
            }
        }
        return Task.FromResult(ToDto(state));
    }

    private async Task<IReadOnlyList<PlayerCareer>> GetCatalogAsync(CancellationToken cancellationToken)
    {
        if (Catalog is not null) return Catalog;
        await CatalogLock.WaitAsync(cancellationToken);
        try
        {
            if (Catalog is not null) return Catalog;
            var relationships = await _relationships.GetAllAsync(cancellationToken);
            Catalog = relationships.GroupBy(x => x.PlayerId).Select(group => new PlayerCareer(
                PlayerDto.FromEntity(group.First().Player),
                group.GroupBy(x => x.TeamId).Select(team => new TeamCareer(
                    TeamDto.FromEntity(team.First().Team),
                    team.Min(x => x.Season.StartYear),
                    team.Max(x => x.Season.EndYear))).ToList(),
                CareerOrderRules.FindConsecutiveClubWindows(group))).ToList();
            return Catalog;
        }
        finally { CatalogLock.Release(); }
    }

    private static void EnsureCandidates<T>(IReadOnlyList<T> candidates)
    {
        if (candidates.Count == 0) throw new InvalidOperationException("Not enough player history exists for this game.");
    }

    private static MissingClubRoundDto ToDto(MissingClubState x) => new(x.Id, x.Player, x.KnownTeams, x.Options, x.Completed, x.Correct, x.Completed ? x.CorrectTeam : null);
    private static CareerOrderRoundDto ToDto(CareerOrderState x) => new(x.Id, x.Player, x.Clubs, x.Completed, x.Correct, x.Completed ? x.CorrectOrder : null);
    private static MysteryPlayerRoundDto ToDto(MysteryState x) => new(x.Id, x.Clues.Take(x.RevealedClueCount).ToList(), x.RevealedClueCount, x.Clues.Count, x.Completed, x.Correct, x.Completed ? x.Player : null);

    private sealed record PlayerCareer(PlayerDto Player, IReadOnlyList<TeamCareer> Teams,
        IReadOnlyList<IReadOnlyList<CareerOrderClubDto>> OrderWindows);
    private sealed record TeamCareer(TeamDto Team, int StartYear, int EndYear);
    private sealed class MissingClubState(Guid id, PlayerDto player, IReadOnlyList<TeamDto> knownTeams, IReadOnlyList<TeamDto> options, TeamDto correctTeam)
    {
        public Guid Id { get; } = id; public PlayerDto Player { get; } = player; public IReadOnlyList<TeamDto> KnownTeams { get; } = knownTeams; public IReadOnlyList<TeamDto> Options { get; } = options; public TeamDto CorrectTeam { get; } = correctTeam; public bool Completed { get; set; } public bool? Correct { get; set; }
    }
    private sealed class CareerOrderState(Guid id, PlayerDto player, IReadOnlyList<CareerOrderClubDto> clubs, IReadOnlyList<CareerOrderClubDto> correctOrder)
    {
        public Guid Id { get; } = id; public PlayerDto Player { get; } = player; public IReadOnlyList<CareerOrderClubDto> Clubs { get; } = clubs; public IReadOnlyList<CareerOrderClubDto> CorrectOrder { get; } = correctOrder; public bool Completed { get; set; } public bool? Correct { get; set; }
    }
    private sealed class MysteryState(Guid id, PlayerDto player, IReadOnlyList<string> clues)
    {
        public Guid Id { get; } = id; public PlayerDto Player { get; } = player; public IReadOnlyList<string> Clues { get; } = clues; public int RevealedClueCount { get; set; } = 1; public bool Completed { get; set; } public bool? Correct { get; set; }
    }
}
