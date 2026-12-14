namespace EuroleagueQuiz.Application.DTOs;

public sealed record PlayerPopularityEntry(int Rank, PlayerDto Player, long Selections);
public sealed record PlayerPopularityPage(string Period, DateOnly? FromDate, DateOnly ToDate,
    DateTime? TrackingStartedAtUtc, long TotalSelections, int TotalPlayers,
    int Page, int TotalPages, IReadOnlyList<PlayerPopularityEntry> Items);
