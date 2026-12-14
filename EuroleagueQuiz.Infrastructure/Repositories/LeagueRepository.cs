using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace EuroleagueQuiz.Infrastructure.Repositories;

public sealed class LeagueRepository(EuroleagueDbContext db) : ILeagueRepository
{
    private const string NameIndex = "IX_Leagues_NormalizedName";
    private static bool IsNameConflict(DbUpdateException exception) => exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: NameIndex };
    public Task<bool> IsNameTakenAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var query = db.Leagues.FromSqlInterpolated($"SELECT * FROM \"Leagues\" WHERE \"NormalizedName\" = upper(btrim({name}))").AsNoTracking();
        if (exceptId is Guid id) query = query.Where(l => l.Id != id);
        return query.AnyAsync(ct);
    }
    private IQueryable<League> Visible => db.Leagues.Where(l=>db.Users.Any(u=>u.Id==l.OwnerId&&!u.IsDeleted));
    public Task<LeagueEmailRecipient?> GetEmailRecipientAsync(Guid userId, CancellationToken ct) => db.Users.AsNoTracking()
        .Where(user => user.Id == userId && !user.IsDeleted && user.EmailConfirmed && user.Email != null && user.Email != "")
        .Select(user => new LeagueEmailRecipient(user.Email!, user.DisplayName)).SingleOrDefaultAsync(ct);
    public Task<bool> IsActiveUserAsync(Guid userId,CancellationToken ct)=>db.Users.AnyAsync(x=>x.Id==userId&&!x.IsDeleted&&x.EmailConfirmed,ct);
    public async Task<(IReadOnlyList<LeagueListItem> Items,int Total)> ListAsync(Guid userId,int page,int size,CancellationToken ct)
    {
        var query=Visible.AsNoTracking().Where(l=>db.LeagueMembers.Any(m=>m.LeagueId==l.Id&&m.UserId==userId));
        var total=await query.CountAsync(ct);
        var leagues=await query.Include(l=>l.Games).OrderByDescending(l=>l.CreatedAtUtc).ThenBy(l=>l.Id).Skip((page-1)*size).Take(size).ToListAsync(ct);
        var ids=leagues.Select(l=>l.Id).ToArray();
        if(ids.Length==0)return(Array.Empty<LeagueListItem>(),total);
        // Batch metadata for the page instead of issuing two queries for every league.
        var counts=await db.LeagueMembers.Where(m=>ids.Contains(m.LeagueId)&&db.Users.Any(u=>u.Id==m.UserId&&!u.IsDeleted))
            .GroupBy(m=>m.LeagueId).Select(g=>new{Id=g.Key,Count=g.Count()}).ToDictionaryAsync(x=>x.Id,x=>x.Count,ct);
        var dates=await db.LeagueMembers.Where(m=>ids.Contains(m.LeagueId)&&m.UserId==userId).ToDictionaryAsync(x=>x.LeagueId,x=>x.JoinedAtUtc,ct);
        return(leagues.Select(l=>new LeagueListItem(l,counts.GetValueOrDefault(l.Id),LeagueParticipation.FromDate(l.CreatedAtUtc,dates[l.Id]))).ToArray(),total);
    }
    public Task<League?> GetForMemberAsync(Guid id,Guid userId,CancellationToken ct)=>Visible.AsNoTracking().Include(l=>l.Games)
        .SingleOrDefaultAsync(l=>l.Id==id&&db.LeagueMembers.Any(m=>m.LeagueId==id&&m.UserId==userId),ct);
    public Task<League?> GetForJoinAsync(Guid id,CancellationToken ct)=>Visible.AsNoTracking().SingleOrDefaultAsync(l=>l.Id==id,ct);
    public Task<LeagueMember?> GetMembershipAsync(Guid id,Guid userId,CancellationToken ct)=>db.LeagueMembers.AsNoTracking().SingleOrDefaultAsync(m=>m.LeagueId==id&&m.UserId==userId,ct);
    public Task<int> MemberCountAsync(Guid id,CancellationToken ct)=>db.LeagueMembers.CountAsync(m=>m.LeagueId==id&&db.Users.Any(u=>u.Id==m.UserId&&!u.IsDeleted),ct);
    public async Task<IReadOnlyList<LeagueMemberInfo>> GetMembersAsync(Guid id,CancellationToken ct)=>await
        (from member in db.LeagueMembers.AsNoTracking() join user in db.Users.AsNoTracking() on member.UserId equals user.Id
         where member.LeagueId==id&&!user.IsDeleted select new LeagueMemberInfo(user.Id,user.DisplayName,member.JoinedAtUtc,member.EligibleFrom)).ToListAsync(ct);
    public async Task AddAsync(League league,LeagueMember owner,CancellationToken ct)
    {
        db.Leagues.Add(league);db.LeagueMembers.Add(owner);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException exception) when (IsNameConflict(exception)) { throw new LeagueNameConflictException(); }
    }
    private async Task<LeagueWriteResult> Locked(Guid id,Func<League,Task<LeagueWriteResult>> operation,CancellationToken ct)
    {
        try { return await db.Database.CreateExecutionStrategy().ExecuteAsync(async()=>{
            db.ChangeTracker.Clear();
            await using var transaction=await db.Database.BeginTransactionAsync(ct);
            var league=await db.Leagues.FromSqlInterpolated($"SELECT * FROM \"Leagues\" WHERE \"Id\" = {id} FOR UPDATE")
                .SingleOrDefaultAsync(ct);
            if(league is null||!await db.Users.AnyAsync(u=>u.Id==league.OwnerId&&!u.IsDeleted,ct))return LeagueWriteResult.NotFound;
            var result=await operation(league);
            if(result==LeagueWriteResult.Applied){await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);}
            return result;
        }); }
        catch (DbUpdateException exception) when (IsNameConflict(exception)) { throw new LeagueNameConflictException(); }
    }
    public Task<LeagueWriteResult> JoinAsync(Guid id,Guid userId,string expectedCodeHash,DateTime now,CancellationToken ct)=>Locked(id,async league=>{
        if(league.AccessCodeHash!=expectedCodeHash)return LeagueWriteResult.CodeChanged;
        if(await db.LeagueMembers.AnyAsync(m=>m.LeagueId==id&&m.UserId==userId,ct))return LeagueWriteResult.AlreadyMember;
        var from=LeagueParticipation.FromDate(league.CreatedAtUtc,now);
        db.LeagueMembers.Add(new LeagueMember{LeagueId=id,UserId=userId,JoinedAtUtc=now,EligibleFrom=from});
        return LeagueWriteResult.Applied;
    },ct);
    public Task<LeagueWriteResult> TransferOwnershipAsync(Guid id, Guid ownerId, Guid newOwnerId, CancellationToken ct) => Locked(id, async league => {
        if (league.OwnerId != ownerId) return LeagueWriteResult.Forbidden;
        if (newOwnerId == ownerId || !await db.LeagueMembers.AnyAsync(member => member.LeagueId == id && member.UserId == newOwnerId
            && db.Users.Any(user => user.Id == newOwnerId && !user.IsDeleted && user.EmailConfirmed), ct))
            return LeagueWriteResult.InvalidMember;
        // Keep both memberships and their join dates. Owner permissions derive only from League.OwnerId.
        league.OwnerId = newOwnerId;
        return LeagueWriteResult.Applied;
    }, ct);
    public Task<LeagueWriteResult> UpdateNameAsync(Guid id, Guid ownerId, string name, CancellationToken ct) => Locked(id, league => {
        if (league.OwnerId != ownerId) return Task.FromResult(LeagueWriteResult.Forbidden);
        league.Name = name;
        return Task.FromResult(LeagueWriteResult.Applied);
    }, ct);
    public Task<LeagueWriteResult> DeleteAsync(Guid id, Guid ownerId, CancellationToken ct) => Locked(id, league => {
        if (league.OwnerId != ownerId) return Task.FromResult(LeagueWriteResult.Forbidden);
        // Only LeagueGames and LeagueMembers cascade from this row. Accounts and attempts are untouched.
        db.Leagues.Remove(league);
        return Task.FromResult(LeagueWriteResult.Applied);
    }, ct);
    public Task<LeagueWriteResult> LeaveAsync(Guid id, Guid userId, CancellationToken ct) => Locked(id, async league => {
        // Recheck ownership while holding the league row lock. Only the caller's membership is removed.
        if (league.OwnerId == userId) return LeagueWriteResult.Forbidden;
        var member = await db.LeagueMembers.SingleOrDefaultAsync(m => m.LeagueId == id && m.UserId == userId, ct);
        if (member is null) return LeagueWriteResult.NotFound;
        db.LeagueMembers.Remove(member);
        return LeagueWriteResult.Applied;
    }, ct);
    public Task<LeagueWriteResult> RemoveMemberAsync(Guid id, Guid ownerId, Guid memberId, CancellationToken ct) => Locked(id, async league => {
        if (league.OwnerId != ownerId || league.OwnerId == memberId) return LeagueWriteResult.Forbidden;
        var member = await db.LeagueMembers.SingleOrDefaultAsync(m => m.LeagueId == id && m.UserId == memberId, ct);
        if (member is null) return LeagueWriteResult.NotFound;
        db.LeagueMembers.Remove(member);
        return LeagueWriteResult.Applied;
    }, ct);
    public Task<LeagueWriteResult> RotateCodeAsync(Guid id,Guid ownerId,string hash,CancellationToken ct)=>Locked(id,league=>{
        if(league.OwnerId!=ownerId)return Task.FromResult(LeagueWriteResult.Forbidden);
        league.AccessCodeHash=hash;return Task.FromResult(LeagueWriteResult.Applied);
    },ct);
    public Task<LeagueWriteResult> UpdateGamesAsync(Guid id,Guid ownerId,IReadOnlyList<string> games,CancellationToken ct)=>Locked(id,async league=>{
        if(league.OwnerId!=ownerId)return LeagueWriteResult.Forbidden;
        var current=await db.LeagueGames.Where(g=>g.LeagueId==id).ToListAsync(ct);
        db.LeagueGames.RemoveRange(current.Where(g=>!games.Contains(g.Game)));
        db.LeagueGames.AddRange(games.Where(g=>current.All(x=>x.Game!=g)).Select(g=>new LeagueGame{LeagueId=id,Game=g}));
        return LeagueWriteResult.Applied;
    },ct);
}
