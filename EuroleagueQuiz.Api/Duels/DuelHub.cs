using System.Security.Claims;
using EuroleagueQuiz.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
namespace EuroleagueQuiz.Api.Duels;
[Authorize]
public sealed class DuelHub(DuelService service, DuelLive live) : Hub
{
    public async Task Subscribe(Guid roomId)
    {
        if (Context.Items.ContainsKey("room")) throw new HubException("Already subscribed.");
        if (!Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) throw new HubException("Sign in again.");
        try
        {
            // Register before returning the completion, so the client can safely become ready.
            await service.PresenceAsync(actor, roomId, Context.ConnectionId, true, Context.ConnectionAborted);
            Context.Items["room"] = roomId; Context.Items["actor"] = actor;
            await Groups.AddToGroupAsync(Context.ConnectionId, roomId.ToString());
        }
        catch (UnauthorizedAccessException) { throw new HubException("You cannot enter this room."); }
        catch (KeyNotFoundException) { throw new HubException("Duel not found."); }
    }
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.TryGetValue("room", out var value) && value is Guid room && Context.Items["actor"] is Guid actor)
        {
            try { await service.PresenceAsync(actor, room, Context.ConnectionId, false, CancellationToken.None); }
            catch (Exception) { live.Disconnect(room, actor, Context.ConnectionId); live.Unhealthy(); }
        }
        await base.OnDisconnectedAsync(exception);
    }
}
