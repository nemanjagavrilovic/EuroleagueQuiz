using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Infrastructure.Identity;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace EuroleagueQuiz.Infrastructure.Repositories;
public sealed class AdminLeagueRepository(EuroleagueDbContext db):IAdminLeagueRepository
{
    public Task<bool> IsActiveAdminAsync(Guid userId,CancellationToken ct)=>db.Users.AnyAsync(u=>u.Id==userId&&!u.IsDeleted&&u.EmailConfirmed
        &&db.UserRoles.Any(ur=>ur.UserId==u.Id&&db.Roles.Any(r=>r.Id==ur.RoleId&&r.Name==AppRoles.Admin)),ct);
    public async Task<AdminLeaguePageDto> GetAsync(string search,int page,CancellationToken ct)
    {
        const int size=20;
        var leagues=db.Leagues.AsNoTracking();
        var total=await leagues.CountAsync(ct);
        var activeMemberships=db.LeagueMembers.AsNoTracking().Where(m=>db.Users.Any(u=>u.Id==m.UserId&&!u.IsDeleted));
        var memberships=await activeMemberships.CountAsync(ct);
        var users=await activeMemberships.Select(m=>m.UserId).Distinct().CountAsync(ct);
        var orphaned=await leagues.CountAsync(l=>db.Users.Any(u=>u.Id==l.OwnerId&&u.IsDeleted),ct);
        var query=from league in leagues join owner in db.Users.AsNoTracking() on league.OwnerId equals owner.Id select new {League=league,Owner=owner};
        if(search.Length>0){var term=search.ToLowerInvariant();query=query.Where(x=>x.League.Name.ToLower().Contains(term)||x.Owner.DisplayName.ToLower().Contains(term));}
        var count=await query.CountAsync(ct);var pages=Math.Max(1,(int)Math.Ceiling(count/(double)size));page=Math.Min(page,pages);
        var rows=await query.OrderByDescending(x=>x.League.CreatedAtUtc).ThenBy(x=>x.League.Id).Skip((page-1)*size).Take(size)
            .Select(x=>new {x.League.Id,x.League.Name,OwnerName=x.Owner.DisplayName,OwnerDeleted=x.Owner.IsDeleted,x.League.CreatedAtUtc,
                MemberCount=activeMemberships.Count(m=>m.LeagueId==x.League.Id)}).ToListAsync(ct);
        var ids=rows.Select(x=>x.Id).ToArray();
        var games=await db.LeagueGames.AsNoTracking().Where(g=>ids.Contains(g.LeagueId)).ToListAsync(ct);
        return new(rows.Select(x=>new AdminLeagueDto(x.Id,x.Name,x.OwnerName,x.OwnerDeleted,x.CreatedAtUtc,x.MemberCount,games.Where(g=>g.LeagueId==x.Id).Select(g=>g.Game).OrderBy(g=>g).ToArray())).ToArray(),page,pages,count,total,users,memberships,orphaned);
    }
    public async Task<LeagueWriteResult> DeleteAsync(Guid adminId,Guid leagueId,CancellationToken ct)=>await db.Database.CreateExecutionStrategy().ExecuteAsync(async()=>{
        db.ChangeTracker.Clear();await using var transaction=await db.Database.BeginTransactionAsync(ct);
        if(!await IsActiveAdminAsync(adminId,ct))return LeagueWriteResult.Forbidden;
        var league=await db.Leagues.FromSqlInterpolated($"SELECT * FROM \"Leagues\" WHERE \"Id\"={leagueId} FOR UPDATE").SingleOrDefaultAsync(ct);
        if(league is null)return LeagueWriteResult.NotFound;
        db.Leagues.Remove(league);await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return LeagueWriteResult.Applied;
    });
}
