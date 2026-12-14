using System.Net;
using System.Text.Json;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Infrastructure.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EuroleagueQuiz.Tests;

public sealed class LeagueOwnershipEmailTests
{
    [Fact]
    public async Task Resend_message_uses_confirmed_recipient_configured_portal_and_escaped_html()
    {
        var handler = new CaptureHandler(HttpStatusCode.OK);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.resend.com/") };
        var sender = Sender(http, "https://portal.example.invalid/");
        var leagueId = Guid.NewGuid();
        await sender.SendAsync(new("new-owner@example.invalid", "<b>Jane</b>", leagueId, "Hoop <script>bad</script> & friends"), default);
        Assert.Equal(1, handler.Calls);
        Assert.Equal("https://api.resend.com/emails", handler.Url);
        using var document = JsonDocument.Parse(handler.Body!);
        var payload = document.RootElement;
        Assert.Equal("new-owner@example.invalid", Assert.Single(payload.GetProperty("to").EnumerateArray()).GetString());
        Assert.Equal("You are now a league owner | Pick & Roll", payload.GetProperty("subject").GetString());
        var html = payload.GetProperty("html").GetString()!;
        var text = payload.GetProperty("text").GetString()!;
        var url = $"https://portal.example.invalid/leagues/{leagueId:D}";
        Assert.Contains(url, html); Assert.Contains(url, text);
        Assert.Contains("Open your league", html);
        Assert.Contains("&lt;b&gt;Jane&lt;/b&gt;", html);
        Assert.Contains("Hoop &lt;script&gt;bad&lt;/script&gt; &amp; friends", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("previous owner remains a regular member", text);
        Assert.Contains("Existing scores and memberships are unchanged", text);
        Assert.False(payload.TryGetProperty("reply_to", out _));
    }

    [Fact]
    public async Task Invalid_portal_url_does_not_send_a_broken_or_unsafe_email()
    {
        var handler = new CaptureHandler(HttpStatusCode.OK);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.resend.com/") };
        await Assert.ThrowsAsync<InvalidOperationException>(() => Sender(http, "javascript:alert(1)")
            .SendAsync(new("owner@example.invalid", "Owner", Guid.NewGuid(), "League"), default));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Provider_rejection_is_propagated_to_the_services_best_effort_delivery_handler()
    {
        var handler = new CaptureHandler(HttpStatusCode.ServiceUnavailable);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.resend.com/") };
        await Assert.ThrowsAsync<ResendEmailException>(() => Sender(http, "https://portal.example.invalid")
            .SendAsync(new("owner@example.invalid", "Owner", Guid.NewGuid(), "League"), default));
        Assert.Equal(1, handler.Calls);
    }

    private static ResendLeagueOwnershipEmailSender Sender(HttpClient http, string baseUrl)
    {
        var client = new ResendEmailClient(http, Options.Create(new ResendOptions { ApiKey = "test-only", FromAddress = "noreply@example.invalid" }), NullLogger<ResendEmailClient>.Instance);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Client:BaseUrl"] = baseUrl }).Build();
        return new(client, config);
    }

    private sealed class CaptureHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public int Calls; public string? Body; public string? Url;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++; Url = request.RequestUri!.AbsoluteUri;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent("{}") };
        }
    }
}
