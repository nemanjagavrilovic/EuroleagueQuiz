namespace EuroleagueQuiz.Application.Interfaces;

public sealed record LeagueEmailRecipient(string Email, string DisplayName);
public sealed record LeagueOwnershipEmail(string To, string DisplayName, Guid LeagueId, string LeagueName);

public interface ILeagueOwnershipEmailSender
{
    Task SendAsync(LeagueOwnershipEmail email, CancellationToken cancellationToken);
}
