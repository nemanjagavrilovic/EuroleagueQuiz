namespace EuroleagueQuiz.Application.DTOs;
public sealed record CreateDuelRequest(Guid CommandId, string Difficulty);
public sealed record DuelCommand(Guid CommandId, string Action, long Turn = 0, int Cell = -1, long PlayerId = 0, Guid? CandidateId = null, string? InviteToken = null, Guid? MatchId = null);
public sealed record DuelPerson(Guid Id, string Name, string Sign, bool Connected, bool Ready, bool Rematch, int Timeouts, double RecoverySeconds);
public sealed record DuelCell(int Index, string? Sign, string? PlayerName);
public sealed record DuelView(Guid Id, long Revision, string Difficulty, string Phase, DateTime ServerTimeUtc, DateTime ExpiresAtUtc,
 Guid HostId, Guid? OpponentId, IReadOnlyList<DuelPerson> Players, IReadOnlyList<DuelPerson> Candidates, GridDefinitionDto? Grid,
 IReadOnlyList<DuelCell> Cells, Guid? MatchId, Guid? TurnUserId, long Turn, DateTime? DeadlineUtc, double RemainingSeconds,
 Guid? WinnerId, string? Outcome, string? Message, string? InviteToken = null)
{
    public Guid? RematchDeclinedBy { get; init; }
}
