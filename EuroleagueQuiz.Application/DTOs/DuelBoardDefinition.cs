namespace EuroleagueQuiz.Application.DTOs;
// Server-only result; never return the answer catalog in a public controller.
public sealed record DuelBoardDefinition(GridDefinitionDto Grid, List<Dictionary<long, string>> Answers);
