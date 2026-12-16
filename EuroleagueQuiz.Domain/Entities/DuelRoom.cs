namespace EuroleagueQuiz.Domain.Entities;
public sealed class DuelRoom
{
    public Guid Id { get; set; }
    public Guid HostId { get; set; }
    public Guid? OpponentId { get; set; }
    public string InviteHash { get; set; } = ""; public string StateJson { get; set; } = "{}";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? NextActionAtUtc { get; set; }
    public string InstanceId { get; set; } = "";
}
public sealed class DuelCommandReceipt
{
    public Guid RoomId { get; set; }
    public Guid ActorId { get; set; }
    public Guid CommandId { get; set; }
    public string Fingerprint { get; set; } = ""; public string ResponseJson { get; set; } = "";
}
public sealed class DuelMatchResult
{
    public Guid Id { get; set; }
    public Guid RoomId { get; set; }
    public Guid HostId { get; set; }
    public Guid OpponentId { get; set; }
    public Guid? WinnerId { get; set; }
    public string Outcome { get; set; } = ""; public string Difficulty { get; set; } = "";
    public DateTime FinishedAtUtc { get; set; }
}
