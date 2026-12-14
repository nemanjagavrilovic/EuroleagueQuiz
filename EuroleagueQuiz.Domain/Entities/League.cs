namespace EuroleagueQuiz.Domain.Entities;

public sealed class League
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NormalizedName { get; private set; } = "";
    public Guid OwnerId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateOnly StartsOn { get; set; }
    public string AccessCodeHash { get; set; } = "";
    public List<LeagueGame> Games { get; set; } = [];
}
public sealed class LeagueGame
{
    public Guid LeagueId { get; set; }
    public string Game { get; set; } = "";
}
public sealed class LeagueMember
{
    public Guid LeagueId { get; set; }
    public Guid UserId { get; set; }
    public DateTime JoinedAtUtc { get; set; }
    public DateOnly EligibleFrom { get; set; }
}
