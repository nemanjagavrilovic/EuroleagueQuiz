using System.IdentityModel.Tokens.Jwt;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using EuroleagueQuiz.Api.Auditing;
using EuroleagueQuiz.Api.Duels;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
namespace EuroleagueQuiz.Tests;
[Collection("DuelCatalog")]
public sealed class DuelHubProtocolTests
{
    [Fact]
    public async Task Two_authenticated_clients_exchange_notifications_and_reconnect_over_real_signalr_without_database()
    {
        var f = new DuelServiceTests.Fixture(); var room = await f.Create(); await f.Join(room, f.Guest); await f.Approve(room);
        var key = Encoding.UTF8.GetBytes("Isolated-test-signing-key-not-a-real-account-1234");
        var builder = WebApplication.CreateBuilder(); builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IDuelRepository>(f.Repo); builder.Services.AddSingleton<ITeamRepository>(f.Catalog);
        builder.Services.AddSingleton<IPlayerTeamSeasonRepository>(f.Catalog); builder.Services.AddSingleton<IPlayerRepository>(f.Catalog);
        builder.Services.AddSingleton<TimeProvider>(f.Clock); builder.Services.AddScoped<GridService>(); builder.Services.AddScoped<DuelService>();
        builder.Services.AddSingleton<DuelLive>(); builder.Services.AddSingleton<IDuelLive>(sp => sp.GetRequiredService<DuelLive>());
        builder.Services.AddSingleton<IAuditLogWriter>(new NoAudit()); builder.Services.AddSignalR();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false; o.TokenValidationParameters = new() { ValidateIssuer = false, ValidateAudience = false, ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(key), ClockSkew = TimeSpan.Zero };
            o.Events = new() { OnMessageReceived = c => { if (c.Request.Path == "/api/duels/live") c.Token = c.Request.Query["access_token"]; return Task.CompletedTask; } };
        }); builder.Services.AddAuthorization();
        await using var app = builder.Build(); app.UseAuthentication(); app.UseAuthorization(); app.MapHub<DuelHub>("/api/duels/live"); await app.StartAsync();
        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            var ws = new Uri(address.Replace("http:", "ws:") + "/api/duels/live"); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using (var denied = new ClientWebSocket()) await Assert.ThrowsAsync<WebSocketException>(() => denied.ConnectAsync(ws, timeout.Token));
            string Token(Guid user) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims: [new Claim(ClaimTypes.NameIdentifier, user.ToString())], expires: DateTime.UtcNow.AddMinutes(1), signingCredentials: new(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256)));
            using var host = new ClientWebSocket(); using var guest = new ClientWebSocket();
            await host.ConnectAsync(new Uri(ws + "?access_token=" + Token(f.Host)), timeout.Token); await Subscribe(host, room.Id, timeout.Token);
            guest.Options.SetRequestHeader("Authorization", "Bearer " + Token(f.Guest)); await guest.ConnectAsync(ws, timeout.Token); await Subscribe(guest, room.Id, timeout.Token);
            var records = await RecordsUntil(host, j => j.TryGetProperty("target", out var target) && target.GetString() == "Changed", timeout.Token);
            Assert.Contains(records, j => j.TryGetProperty("target", out var target) && target.GetString() == "Changed");
            using (var scope = app.Services.CreateScope())
            {
                var view = await scope.ServiceProvider.GetRequiredService<DuelService>().GetAsync(f.Host, room.Id, timeout.Token);
                Assert.All(view.Players, p => Assert.True(p.Connected));
            }
            await host.CloseAsync(WebSocketCloseStatus.NormalClosure, "test reconnect", timeout.Token);
            using var reconnected = new ClientWebSocket(); reconnected.Options.SetRequestHeader("Authorization", "Bearer " + Token(f.Host));
            await reconnected.ConnectAsync(ws, timeout.Token); await Subscribe(reconnected, room.Id, timeout.Token);
            await reconnected.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", timeout.Token); await guest.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", timeout.Token);
        }
        finally { await app.StopAsync(); }
    }
    private static async Task Subscribe(ClientWebSocket ws, Guid id, CancellationToken ct)
    {
        await Send(ws, "{\"protocol\":\"json\",\"version\":1}", ct); await RecordsUntil(ws, j => !j.TryGetProperty("type", out _), ct);
        await Send(ws, JsonSerializer.Serialize(new { type = 1, invocationId = "subscribe", target = "Subscribe", arguments = new[] { id } }), ct);
        var records = await RecordsUntil(ws, j => j.TryGetProperty("invocationId", out var value) && value.GetString() == "subscribe", ct);
        Assert.DoesNotContain(records, j => j.TryGetProperty("error", out _));
    }
    private static Task Send(ClientWebSocket ws, string json, CancellationToken ct) => ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(json + "\x1e")), WebSocketMessageType.Text, true, ct);
    private static async Task<List<JsonElement>> RecordsUntil(ClientWebSocket ws, Func<JsonElement, bool> condition, CancellationToken ct)
    {
        var records = new List<JsonElement>(); var buffer = new byte[8192]; var text = "";
        while (true) { var received = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct); if (received.MessageType == WebSocketMessageType.Close) throw new Exception("Unexpected hub closure."); text += Encoding.UTF8.GetString(buffer, 0, received.Count); var parts = text.Split('\x1e'); text = parts[^1]; foreach (var part in parts[..^1]) { if (part.Length == 0) continue; var value = JsonDocument.Parse(part).RootElement.Clone(); records.Add(value); if (condition(value)) return records; } }
    }
    private sealed class NoAudit : IAuditLogWriter { public Task WriteAsync(string a, string r, string? et = null, string? ei = null, object? d = null, Guid? actorUserId = null, string? actorType = null, CancellationToken cancellationToken = default) => Task.CompletedTask; }
}
