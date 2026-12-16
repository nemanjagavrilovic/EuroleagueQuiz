using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Domain.Repositories;
public interface IDuelRepository
{
    Task<T> LockedAsync<T>(Guid id, Func<Task<T>> action, CancellationToken ct);
    Task<DuelRoom?> FindAsync(Guid id, CancellationToken ct); void Add(DuelRoom room);
    Task<string?> ActiveNameAsync(Guid userId, CancellationToken ct);
    Task<DuelCommandReceipt?> ReceiptAsync(Guid roomId, Guid actorId, Guid commandId, CancellationToken ct);
    void Add(DuelCommandReceipt receipt); void Add(DuelMatchResult result);
    Task<IReadOnlyList<Guid>> DueAsync(DateTime now, string instanceId, CancellationToken ct);
    Task<IReadOnlyList<DuelMatchResult>> HistoryAsync(Guid userId, int page, CancellationToken ct);
    Task<DuelHistoryPage> HistoryPageAsync(Guid userId, int page, CancellationToken ct);
    void Add(AuditLog auditLog);
    Task SaveAsync(CancellationToken ct);
}

public sealed record DuelHistoryEntry(Guid Id, Guid RoomId, Guid HostId, Guid OpponentId, string OpponentName,
    Guid? WinnerId, string Outcome, string Difficulty, DateTime FinishedAtUtc);
public sealed record DuelHistoryPage(IReadOnlyList<DuelHistoryEntry> Items, int Page, int PageSize, int TotalCount);
