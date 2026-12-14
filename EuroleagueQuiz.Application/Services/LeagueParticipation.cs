namespace EuroleagueQuiz.Application.Services;

public static class LeagueParticipation
{
    // Ranked attempts are daily: joining includes already-saved results from that UTC day.
    public static DateOnly FromDate(DateTime createdAtUtc, DateTime joinedAtUtc)
    {
        var created=DateOnly.FromDateTime(createdAtUtc);var joined=DateOnly.FromDateTime(joinedAtUtc);
        return created>joined?created:joined;
    }
}
