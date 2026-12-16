using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Domain.Repositories;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace EuroleagueQuiz.Infrastructure.Repositories;
public sealed class DuelRepository(EuroleagueDbContext db) : IDuelRepository
{
    public async Task<T> LockedAsync<T>(Guid id, Func<Task<T>> action, CancellationToken ct) =>
     await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
     {
         db.ChangeTracker.Clear(); await using var tx = await db.Database.BeginTransactionAsync(ct);
         var key = BitConverter.ToInt64(id.ToByteArray(), 0);
         await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", ct);
         var result = await action(); await tx.CommitAsync(ct); return result;
     });
    public Task<DuelRoom?> FindAsync(Guid id, CancellationToken ct) => db.DuelRooms.SingleOrDefaultAsync(x => x.Id == id, ct);
    public void Add(AuditLog auditLog) => db.AuditLogs.Add(auditLog);
    public void Add(DuelRoom room) => db.DuelRooms.Add(room);
    public Task<string?> ActiveNameAsync(Guid id, CancellationToken ct) => db.Users.AsNoTracking().Where(u => u.Id == id && !u.IsDeleted && !u.MustChangePassword && u.EmailConfirmed).Select(u => u.Nickname ?? u.DisplayName).SingleOrDefaultAsync(ct);
    public Task<DuelCommandReceipt?> ReceiptAsync(Guid room, Guid actor, Guid command, CancellationToken ct) => db.DuelCommandReceipts.SingleOrDefaultAsync(x => x.RoomId == room && x.ActorId == actor && x.CommandId == command, ct);
    public void Add(DuelCommandReceipt receipt) => db.DuelCommandReceipts.Add(receipt);
    public void Add(DuelMatchResult result) => db.DuelMatchResults.Add(result);
    public async Task<IReadOnlyList<Guid>> DueAsync(DateTime now, string instance, CancellationToken ct) => await db.DuelRooms.AsNoTracking().Where(r => r.NextActionAtUtc != null && (r.NextActionAtUtc <= now || r.InstanceId != instance)).OrderBy(r => r.NextActionAtUtc).Select(r => r.Id).Take(200).ToListAsync(ct);
    public async Task<IReadOnlyList<DuelMatchResult>> HistoryAsync(Guid user, int page, CancellationToken ct) => await db.DuelMatchResults.AsNoTracking().Where(m => m.HostId == user || m.OpponentId == user).OrderByDescending(m => m.FinishedAtUtc).ThenBy(m => m.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * 10).Take(10).ToListAsync(ct);
    public async Task<DuelHistoryPage> HistoryPageAsync(Guid user, int page, CancellationToken ct)
    {
        const int size = 10;
        var query = db.DuelMatchResults.AsNoTracking().Where(m => m.HostId == user || m.OpponentId == user);
        var total = await query.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)size)));
        var items = await DuelHistoryQueries.ForUser(query, db.Users.AsNoTracking(), user,
            skip: (page - 1) * size, take: size).ToListAsync(ct);
        return new(items, page, size, total);
    }
    public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
}
