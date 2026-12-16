using EuroleagueQuiz.Api.Auditing;
using EuroleagueQuiz.Application.Interfaces;
using Microsoft.AspNetCore.SignalR;
namespace EuroleagueQuiz.Api.Duels;
public sealed class DuelLive(IHubContext<DuelHub> hub, IServiceScopeFactory scopes, ILogger<DuelLive> logger) : IDuelLive
{
    private readonly Dictionary<(Guid Room, Guid User), HashSet<string>> connections = new();
    public string InstanceId { get; private set; } = Guid.NewGuid().ToString("N");
    private bool unhealthy;
    public bool IsHealthy => !unhealthy;
    public void Unhealthy() { lock (connections) { if (!unhealthy) { unhealthy = true; InstanceId = Guid.NewGuid().ToString("N"); } } }
    public void Healthy() { lock (connections) unhealthy = false; }
    public bool Connected(Guid room, Guid user) { lock (connections) return connections.TryGetValue((room, user), out var set) && set.Count > 0; }
    public void Connect(Guid room, Guid user, string id) { lock (connections) { if (!connections.TryGetValue((room, user), out var set)) connections[(room, user)] = set = []; set.Add(id); } }
    public void Disconnect(Guid room, Guid user, string id) { lock (connections) { if (connections.TryGetValue((room, user), out var set)) { set.Remove(id); if (set.Count == 0) connections.Remove((room, user)); } } }
    public async Task ChangedAsync(Guid room, CancellationToken ct) { try { await hub.Clients.Group(room.ToString()).SendAsync("Changed", room, ct); } catch (Exception ex) { logger.LogWarning(ex, "Duel notification failed; snapshot polling will reconcile."); } }
    public async Task AuditAsync(Guid room, Guid? actor, string action, object? details, CancellationToken ct)
    {
        using var scope = scopes.CreateScope(); await scope.ServiceProvider.GetRequiredService<IAuditLogWriter>().WriteAsync(
         "Duel." + action, "Success", "DuelRoom", room.ToString(), details, actor, actor.HasValue ? "User" : "System", ct);
    }
}
