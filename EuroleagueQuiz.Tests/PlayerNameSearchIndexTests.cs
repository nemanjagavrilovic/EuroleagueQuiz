using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Tests;
public sealed class PlayerNameSearchIndexTests
{
    private static Player MakePlayer(long id, string name, string first, string last)
    {
        var player = new Player(id.ToString(), name);
        typeof(Player).GetProperty(nameof(Player.Id))!.SetValue(player, id);
        player.Update(name, first, last, null, null, null); return player;
    }
    private static PlayerNameSearchIndex Index() => new([
        MakePlayer(1, "JOVIĆ, STEFAN", "Stefan", "Jović"),
        MakePlayer(2, "MIROTIĆ, NIKOLA", "Nikola", "Mirotić"),
        MakePlayer(3, "MILUTINOV, NIKOLA", "Nikola", "Milutinov")]);
    [Theory]
    [InlineData("Jovic")]
    [InlineData("Jović")]
    [InlineData("STEFAN JOVIC")]
    [InlineData("jovic stefan")]
    [InlineData("jov")]
    public void Accent_case_and_name_order_do_not_hide_a_player(string term) => Assert.Equal(1, Assert.Single(Index().Search(term, 10)).Id);
    [Fact]
    public void Full_and_partial_names_match_the_expected_player()
    {
        Assert.Equal(2, Assert.Single(Index().Search("Nikola Mirotic", 10)).Id);
        Assert.Equal(2, Assert.Single(Index().Search("Miro", 10)).Id);
        Assert.Equal(2, Index().Search("nikola", 10).Count);
    }
    [Fact]
    public void Every_word_must_match_and_metacharacters_are_literal()
    {
        Assert.Empty(Index().Search("Stefan Mirotic", 10)); Assert.Empty(Index().Search("%", 10)); Assert.Empty(Index().Search("_", 10));
    }
    [Fact]
    public void Results_are_bounded_stable_and_empty_terms_return_no_players()
    {
        var index = Index(); Assert.Empty(index.Search("   ", 10)); Assert.Empty(index.Search("nikola", 0));
        Assert.Single(index.Search("nikola", 1)); Assert.Equal(index.Search("nikola", 10).Select(x => x.Id), index.Search("NIKOLA", 10).Select(x => x.Id));
    }
}
