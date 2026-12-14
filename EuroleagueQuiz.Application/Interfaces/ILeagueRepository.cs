using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Application.Interfaces;

public enum LeagueWriteResult { Applied, NotFound, Forbidden, CodeChanged, AlreadyMember, InvalidMember }
public sealed record LeagueListItem(League League, int MemberCount, DateOnly EligibleFrom);
public interface ILeagueRepository
{
    Task<bool> IsNameTakenAsync(string name, Guid? exceptId, CancellationToken ct);
    Task<LeagueEmailRecipient?> GetEmailRecipientAsync(Guid userId, CancellationToken ct);
    Task<bool> IsActiveUserAsync(Guid userId, CancellationToken ct);
    Task<(IReadOnlyList<LeagueListItem> Items, int Total)> ListAsync(Guid userId, int page, int size, CancellationToken ct);
    Task<League?> GetForMemberAsync(Guid id, Guid userId, CancellationToken ct);
    Task<League?> GetForJoinAsync(Guid id, CancellationToken ct);
    Task<LeagueMember?> GetMembershipAsync(Guid id, Guid userId, CancellationToken ct);
    Task<int> MemberCountAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<LeagueMemberInfo>> GetMembersAsync(Guid id, CancellationToken ct);
    Task AddAsync(League league, LeagueMember owner, CancellationToken ct);
    Task<LeagueWriteResult> JoinAsync(Guid id, Guid userId, string expectedCodeHash, DateTime now, CancellationToken ct);
    Task<LeagueWriteResult> TransferOwnershipAsync(Guid id, Guid ownerId, Guid newOwnerId, CancellationToken ct);
    Task<LeagueWriteResult> UpdateNameAsync(Guid id, Guid ownerId, string name, CancellationToken ct);
    Task<LeagueWriteResult> DeleteAsync(Guid id, Guid ownerId, CancellationToken ct);
    Task<LeagueWriteResult> LeaveAsync(Guid id, Guid userId, CancellationToken ct);
    Task<LeagueWriteResult> RemoveMemberAsync(Guid id, Guid ownerId, Guid memberId, CancellationToken ct);
    Task<LeagueWriteResult> RotateCodeAsync(Guid id, Guid ownerId, string hash, CancellationToken ct);
    Task<LeagueWriteResult> UpdateGamesAsync(Guid id, Guid ownerId, IReadOnlyList<string> games, CancellationToken ct);
}
public interface ILeagueAccessCodes
{
    string Generate();
    string Hash(string code);
    bool Verify(string hash, string code);
}
public interface ILeagueService
{
    Task<LeaguePageDto> ListAsync(Guid userId, int page, CancellationToken ct);
    Task<LeagueDto> GetAsync(Guid userId, Guid id, CancellationToken ct);
    Task<LeagueAccessDto> CreateAsync(Guid userId, CreateLeagueRequest request, CancellationToken ct);
    Task<LeagueDto> JoinAsync(Guid userId, Guid id, JoinLeagueRequest request, CancellationToken ct);
    Task<LeagueDto> TransferOwnershipAsync(Guid userId, Guid id, TransferLeagueOwnershipRequest request, CancellationToken ct);
    Task<LeagueDto> UpdateNameAsync(Guid userId, Guid id, UpdateLeagueNameRequest request, CancellationToken ct);
    Task DeleteAsync(Guid userId, Guid id, CancellationToken ct);
    Task LeaveAsync(Guid userId, Guid id, CancellationToken ct);
    Task RemoveMemberAsync(Guid userId, Guid id, Guid memberId, CancellationToken ct);
    Task<LeagueAccessDto> RotateCodeAsync(Guid userId, Guid id, CancellationToken ct);
    Task<LeagueDto> UpdateGamesAsync(Guid userId, Guid id, UpdateLeagueGamesRequest request, CancellationToken ct);
    Task<LeagueMembersDto> MembersAsync(Guid userId, Guid id, int page, CancellationToken ct);
    Task<LeaderboardDto> LeaderboardAsync(Guid userId, Guid id, string period, string game, int page, CancellationToken ct);
}
public sealed class LeagueActionException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed class LeagueNameConflictException : Exception { public LeagueNameConflictException() : base("This league name is already taken. Choose another name.") { } }
