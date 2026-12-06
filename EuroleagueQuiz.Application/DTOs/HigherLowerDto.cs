namespace EuroleagueQuiz.Application.DTOs;
public sealed record HigherLowerQuestion(string PlayerName, string PlayerExternalId, string Season, string Statistic, string Unit, decimal Threshold, int GamesPlayed);
public sealed record HigherLowerResult(int QuestionNumber, bool Correct, decimal ActualValue, decimal Threshold, string Statistic, string Unit, int? Attempts);
public sealed record HigherLowerDto(Guid SessionId, long ChallengeId, DateOnly Date, DateTime ResetsAtUtc, int QuestionNumber,
    int TotalQuestions, int PointsAtRisk, int Score, bool Completed, bool Answered, bool LeaderboardEligible,
    HigherLowerQuestion? Question, HigherLowerResult? LastResult);
public sealed record HigherLowerCommand(long ChallengeId, Guid CommandId, int QuestionNumber, string Action);
