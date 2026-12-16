namespace EuroleagueQuiz.Application.Interfaces;
public interface IDuelLive
{
    bool IsHealthy { get; }
    string InstanceId { get; }
    bool Connected(Guid room, Guid user);
    void Connect(Guid room, Guid user, string connection); void Disconnect(Guid room, Guid user, string connection);
    Task ChangedAsync(Guid room, CancellationToken ct);
    Task AuditAsync(Guid room, Guid? actor, string action, object? details, CancellationToken ct);
}
