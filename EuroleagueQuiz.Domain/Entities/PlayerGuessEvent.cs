namespace EuroleagueQuiz.Domain.Entities;

// Aggregate game activity only: no user, guest, IP address or entered search text is stored.
public sealed class PlayerGuessEvent
{
    public Guid Id { get; set; }
    public long PlayerId { get; set; }
    public string Game { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; }
}
