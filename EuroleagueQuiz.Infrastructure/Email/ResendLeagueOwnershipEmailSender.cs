using EuroleagueQuiz.Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace EuroleagueQuiz.Infrastructure.Email;

public sealed class ResendLeagueOwnershipEmailSender(ResendEmailClient client, IConfiguration configuration) : ILeagueOwnershipEmailSender
{
    public Task SendAsync(LeagueOwnershipEmail email, CancellationToken cancellationToken)
    {
        var baseUrl = configuration["Client:BaseUrl"]?.TrimEnd('/');
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("Client:BaseUrl must be a valid HTTP(S) URL for league notifications.");
        var url = $"{baseUrl}/leagues/{email.LeagueId:D}";
        var content = AccountEmailTemplates.LeagueOwnership(email.DisplayName, email.LeagueName, url);
        return client.SendAsync(email.To, "You are now a league owner | Pick & Roll", content.Text, null, cancellationToken, content.Html);
    }
}
