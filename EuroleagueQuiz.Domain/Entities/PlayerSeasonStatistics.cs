namespace EuroleagueQuiz.Domain.Entities;

// Statistics source identity is kept separate from roster-provider identities.
public sealed class PlayerSeasonStatistics
{
    public long Id { get; set; }
    public int SeasonStartYear { get; set; }
    public string PlayerExternalId { get; set; } = "";
    public string PlayerName { get; set; } = "";
    public int GamesPlayed { get; set; }
    public int Points { get; set; }
    public int Assists { get; set; }
    public int Rebounds { get; set; }
    public int FreeThrowsMade { get; set; }
    public int FreeThrowsAttempted { get; set; }
    public int TwoPointsMade { get; set; }
    public int TwoPointsAttempted { get; set; }
    public int ThreePointsMade { get; set; }
    public int ThreePointsAttempted { get; set; }
}
