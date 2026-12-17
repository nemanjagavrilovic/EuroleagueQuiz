using System.Reflection;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Domain.Repositories;

namespace EuroleagueQuiz.Tests;

[Collection("DuelCatalog")]
public sealed class DuelRematchGenerationTests
{
    [Theory]
    [InlineData(GridDifficulty.Easy)]
    [InlineData(GridDifficulty.Normal)]
    [InlineData(GridDifficulty.Hard)]
    [InlineData(GridDifficulty.Legend)]
    public async Task Replaces_all_six_when_difficulty_scores_are_equal(GridDifficulty level)
    {
        var fixture = new Fixture(12);
        var board = await fixture.Service.CreateDuelBoardAsync(default, level, [fixture.Previous]);
        Assert.Equal(6, NewClubs(board.Grid));
        Assert.Equal(level.ToString(), board.Grid.Difficulty);
        AssertValid(board);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task Uses_the_maximum_available_replacements_when_difficulty_scores_are_equal(int available)
    {
        var fixture = new Fixture(6 + available);
        var board = await fixture.Service.CreateDuelBoardAsync(default, GridDifficulty.Normal, [fixture.Previous]);
        Assert.Equal(available, NewClubs(board.Grid));
        AssertValid(board);
        Assert.False(SameLayout(fixture.Previous, board.Grid));
    }

    [Fact]
    public async Task Does_not_use_singleton_intersections_to_force_six_replacements()
    {
        var fixture = new Fixture(12, validClubLimit: 8);
        var board = await fixture.Service.CreateDuelBoardAsync(default, GridDifficulty.Hard, [fixture.Previous]);
        Assert.Equal(2, NewClubs(board.Grid));
        AssertValid(board);
    }

    [Fact]
    public async Task Replacements_are_relative_to_latest_board_not_union_of_history()
    {
        var fixture = new Fixture(12);
        var older = new GridDefinitionDto(fixture.Teams.Skip(6).Take(3).Select(TeamDto.FromEntity).ToList(),
            fixture.Teams.Skip(9).Take(3).Select(TeamDto.FromEntity).ToList(), "Normal");
        var board = await fixture.Service.CreateDuelBoardAsync(default, GridDifficulty.Normal, [older, fixture.Previous]);
        Assert.Equal(6, NewClubs(board.Grid));
        Assert.False(SameLayout(older, board.Grid));
        AssertValid(board);
    }

    [Fact]
    public async Task Cancelled_generation_does_not_return_a_partial_board()
    {
        var fixture = new Fixture(12);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Service.CreateDuelBoardAsync(
            cancellation.Token, GridDifficulty.Normal, [fixture.Previous]));
    }

    [Fact]
    public async Task Normal_solo_first_duel_and_rematch_use_the_same_familiar_club_pool()
    {
        var f = new Fixture(12, familiarClubLimit: 6);
        var solo = await f.Service.CreateGridAsync(default, difficulty: GridDifficulty.Normal);
        var first = await f.Service.CreateDuelBoardAsync(default, GridDifficulty.Normal, []);
        var rematch = await f.Service.CreateDuelBoardAsync(default, GridDifficulty.Normal, [f.Previous]);
        Assert.Equal(0, NewClubs(solo)); Assert.Equal(0, NewClubs(first.Grid)); Assert.Equal(0, NewClubs(rematch.Grid));
        Assert.False(SameLayout(f.Previous, rematch.Grid)); AssertValid(first); AssertValid(rematch);
    }
    [Fact]
    public async Task Easy_repeats_clubs_with_many_answers_instead_of_preferring_six_harder_new_clubs()
    {
        var f = new Fixture(12, oldPairPlayers: 10);
        var rematch = await f.Service.CreateDuelBoardAsync(default, GridDifficulty.Easy, [f.Previous]);
        Assert.Equal(0, NewClubs(rematch.Grid));
        Assert.All(rematch.Answers, answers => Assert.Equal(10, answers.Count));
        AssertValid(rematch); Assert.False(SameLayout(f.Previous, rematch.Grid));
    }
    private static int NewClubs(GridDefinitionDto grid) => grid.RowTeams.Concat(grid.ColumnTeams).Count(t => t.Id > 6);
    private static bool SameLayout(GridDefinitionDto a, GridDefinitionDto b)
    {
        var rows = a.RowTeams.Select(t => t.Id).ToHashSet(); var columns = a.ColumnTeams.Select(t => t.Id).ToHashSet();
        return rows.SetEquals(b.RowTeams.Select(t => t.Id)) && columns.SetEquals(b.ColumnTeams.Select(t => t.Id)) ||
            rows.SetEquals(b.ColumnTeams.Select(t => t.Id)) && columns.SetEquals(b.RowTeams.Select(t => t.Id));
    }
    private static void AssertValid(DuelBoardDefinition board)
    {
        Assert.Equal(6, board.Grid.RowTeams.Concat(board.Grid.ColumnTeams).Select(t => t.Id).Distinct().Count());
        Assert.Equal(9, board.Answers.Count);
        Assert.All(board.Answers, answers => Assert.True(answers.Keys.Distinct().Count() >= 2));
    }

    private sealed class Fixture : IGridCatalogRepository
    {
        public Team[] Teams { get; }
        public GridDefinitionDto Previous { get; }
        public GridService Service { get; }
        private readonly GridCatalogData data;
        public Fixture(int clubs, int validClubLimit = int.MaxValue, int familiarClubLimit = 0, int oldPairPlayers = 2)
        {
            typeof(GridService).GetField("Catalog", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, null);
            Teams = Enumerable.Range(1, clubs).Select(i =>
            {
                var team = new Team(i.ToString(), "Club " + i);
                typeof(Team).GetProperty(nameof(Team.Id))!.SetValue(team, (long)i); return team;
            }).ToArray();
            var players = new List<GridCatalogPlayer>(); var memberships = new List<GridCatalogMembership>();
            long id = 0;
            for (var a = 0; a < clubs; a++)
                for (var b = a + 1; b < clubs; b++)
                    for (var answer = 0; answer < (b < validClubLimit ? (b < 6 ? oldPairPlayers : 2) : 1); answer++)
                    {
                        players.Add(new(++id, "Player " + id, "Player", id.ToString()));
                        foreach (var team in new[] { a, b })
                            foreach (var year in team < familiarClubLimit ? Enumerable.Range(2020, 6) : [2025])
                                memberships.Add(new(id, Teams[team].Id, year, year));
                    }
            data = new(Teams, players, memberships);
            Previous = new(Teams.Take(3).Select(TeamDto.FromEntity).ToList(), Teams.Skip(3).Take(3).Select(TeamDto.FromEntity).ToList(), "Normal");
            Service = new GridService(null!, null!, this);
        }
        public Task<GridCatalogData> ReadAsync(CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(data); }
    }
}
