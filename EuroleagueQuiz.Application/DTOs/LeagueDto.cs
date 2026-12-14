using System.ComponentModel.DataAnnotations;
namespace EuroleagueQuiz.Application.DTOs;

public sealed record CreateLeagueRequest([Required, StringLength(60, MinimumLength=3)] string Name, [Required, MinLength(1), MaxLength(7)] string[] Games, string? Start = null);
public sealed record UpdateLeagueNameRequest([Required, StringLength(60, MinimumLength=3)] string Name);
public sealed record TransferLeagueOwnershipRequest([Required] Guid NewOwnerId);
public sealed record JoinLeagueRequest([Required, StringLength(12, MinimumLength=6)] string Code);
public sealed record UpdateLeagueGamesRequest([Required, MinLength(1), MaxLength(7)] string[] Games);
public sealed record LeagueDto(Guid Id, string Name, DateOnly StartsOn, DateTime CreatedAtUtc,
    IReadOnlyList<string> Games, int MemberCount, bool IsOwner, bool CanEditGames, DateOnly EligibleFrom);
public sealed record LeaguePageDto(IReadOnlyList<LeagueDto> Items, int Page, int TotalPages, int TotalCount);
public sealed record LeagueAccessDto(LeagueDto League, string AccessCode);
public sealed record LeagueMemberDto(string DisplayName, bool IsOwner, bool IsCurrentUser, DateOnly JoinedOn, DateOnly EligibleFrom, Guid? UserId = null);
public sealed record LeagueMembersDto(IReadOnlyList<LeagueMemberDto> Items, int Page, int TotalPages, int TotalCount);
public sealed record LeagueMemberInfo(Guid UserId, string DisplayName, DateTime JoinedAtUtc, DateOnly EligibleFrom);
