using Microsoft.Extensions.Logging;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Domain.Auditing;
using EuroleagueQuiz.Domain.Entities;

namespace EuroleagueQuiz.Application.Services;

public sealed class LeagueService(ILeagueRepository repository, ILeaderboardRepository scores, ILeagueAccessCodes codes,
    TimeProvider clock, ILeagueOwnershipEmailSender ownershipEmail, ILogger<LeagueService> logger) : ILeagueService
{
    private const int PageSize = 20;
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
    private static void Page(int page) { if (page is <1 or >1_000_000) throw new ArgumentException("Choose a page between 1 and 1000000."); }
    private async Task Active(Guid user, CancellationToken ct)
    {
        if (user == Guid.Empty || !await repository.IsActiveUserAsync(user,ct))
            throw new LeagueActionException(403,"An active, confirmed account is required.");
    }
    private async Task<League> Member(Guid user, Guid id, CancellationToken ct)
    {
        await Active(user,ct);
        return await repository.GetForMemberAsync(id,user,ct)
            ?? throw new LeagueActionException(404,"League not found or you are not a member.");
    }
    private async Task<LeagueDto> Dto(League league, Guid user, CancellationToken ct)
    {
        var membership=await repository.GetMembershipAsync(league.Id,user,ct)
            ?? throw new LeagueActionException(404,"League membership not found.");
        return Dto(league,user,await repository.MemberCountAsync(league.Id,ct),LeagueParticipation.FromDate(league.CreatedAtUtc,membership.JoinedAtUtc));
    }
    private static LeagueDto Dto(League league,Guid user,int count,DateOnly eligibleFrom)=>new(league.Id,league.Name,DateOnly.FromDateTime(league.CreatedAtUtc),league.CreatedAtUtc,
        GameAuditCatalog.Games.Where(g=>league.Games.Any(x=>x.Game==g.Game)).Select(g=>g.Game).ToArray(),count,league.OwnerId==user,league.OwnerId==user,eligibleFrom);
    public async Task<LeaguePageDto> ListAsync(Guid userId,int page,CancellationToken ct)
    {
        Page(page);await Active(userId,ct);
        var (items,total)=await repository.ListAsync(userId,page,PageSize,ct);
        var pages=Math.Max(1,(int)Math.Ceiling(total/(double)PageSize));
        if(page>pages){page=pages;(items,total)=await repository.ListAsync(userId,page,PageSize,ct);}
        return new(items.Select(item=>Dto(item.League,userId,item.MemberCount,item.EligibleFrom)).ToArray(),page,pages,total);
    }
    public async Task<LeagueDto> GetAsync(Guid userId,Guid id,CancellationToken ct)=>await Dto(await Member(userId,id,ct),userId,ct);
    public async Task<LeagueAccessDto> CreateAsync(Guid userId,CreateLeagueRequest request,CancellationToken ct)
    {
        await Active(userId,ct);
        var name=ValidateName(request.Name);
        var games=ValidateGames(request.Games);
        if (await repository.IsNameTakenAsync(name, null, ct)) throw NameConflict();
        var now=clock.GetUtcNow().UtcDateTime;var today=DateOnly.FromDateTime(now);
        var starts=today; // Start is retained in the request only for older clients; scheduling is no longer used.
        var code=codes.Generate();
        var league=new League {Name=name,OwnerId=userId,CreatedAtUtc=now,StartsOn=starts,AccessCodeHash=codes.Hash(code)};
        league.Games=games.Select(g=>new LeagueGame{LeagueId=league.Id,Game=g}).ToList();
        try { await repository.AddAsync(league,new LeagueMember{LeagueId=league.Id,UserId=userId,JoinedAtUtc=now,EligibleFrom=starts},ct); }
        catch (LeagueNameConflictException) { throw NameConflict(); }
        return new(await Dto(league,userId,ct),code);
    }
    public async Task<LeagueDto> JoinAsync(Guid userId,Guid id,JoinLeagueRequest request,CancellationToken ct)
    {
        await Active(userId,ct);
        var existing=await repository.GetForMemberAsync(id,userId,ct);
        if(existing is not null)return await Dto(existing,userId,ct);
        var code=request.Code?.Trim().ToUpperInvariant()??"";
        var league=await repository.GetForJoinAsync(id,ct);
        if(code.Length is not (6 or 12) || !code.All(char.IsAsciiLetterOrDigit) || league is null || !codes.Verify(league.AccessCodeHash,code))
            throw new LeagueActionException(400,"The league or access code is invalid.");
        var result=await repository.JoinAsync(id,userId,league.AccessCodeHash,clock.GetUtcNow().UtcDateTime,ct);
        if(result is not (LeagueWriteResult.Applied or LeagueWriteResult.AlreadyMember))
            throw new LeagueActionException(400,"The league or access code is invalid. Ask the owner for the latest code.");
        return await GetAsync(userId,id,ct);
    }
    public async Task<LeagueDto> TransferOwnershipAsync(Guid userId, Guid id, TransferLeagueOwnershipRequest request, CancellationToken ct)
    {
        var league = await Member(userId, id, ct);
        if (league.OwnerId != userId)
            throw new LeagueActionException(403, "Only the owner can transfer league ownership.");
        if (request.NewOwnerId == Guid.Empty || request.NewOwnerId == userId
            || await repository.GetMembershipAsync(id, request.NewOwnerId, ct) is null
            || !await repository.IsActiveUserAsync(request.NewOwnerId, ct))
            throw new LeagueActionException(400, "Choose another active, confirmed member of this league.");
        CheckWrite(await repository.TransferOwnershipAsync(id, userId, request.NewOwnerId, ct));
        var result = await GetAsync(userId, id, ct);
        // Ownership is already committed. Delivery failure must never report the transfer as failed.
        try
        {
            var recipient = await repository.GetEmailRecipientAsync(request.NewOwnerId, ct);
            if (recipient is not null)
                await ownershipEmail.SendAsync(new(recipient.Email, recipient.DisplayName, id, result.Name), ct);
            else
                logger.LogWarning("Ownership transferred for league {LeagueId}, but the new owner {UserId} has no eligible email recipient.", id, request.NewOwnerId);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Ownership transferred for league {LeagueId}, but notification to new owner {UserId} failed ({FailureType}).",
                id, request.NewOwnerId, exception.GetType().Name);
        }
        return result;
    }
    private static LeagueActionException NameConflict() => new(409,"This league name is already taken. Choose another name.");
    private static string ValidateName(string? value)
    {
        var name = value?.Trim() ?? "";
        if (name.Length is < 3 or > 60 || name.Any(char.IsControl))
            throw new ArgumentException("Use a league name of 3–60 characters.");
        return name;
    }
    public async Task<LeagueDto> UpdateNameAsync(Guid userId, Guid id, UpdateLeagueNameRequest request, CancellationToken ct)
    {
        var league = await Member(userId, id, ct);
        if (league.OwnerId != userId)
            throw new LeagueActionException(403, "Only the owner can rename this league.");
        var name = ValidateName(request.Name);
        if (await repository.IsNameTakenAsync(name,id,ct)) throw NameConflict();
        try { CheckWrite(await repository.UpdateNameAsync(id, userId, name, ct)); }
        catch (LeagueNameConflictException) { throw NameConflict(); }
        return await GetAsync(userId, id, ct);
    }
    public async Task DeleteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var league = await Member(userId, id, ct);
        if (league.OwnerId != userId)
            throw new LeagueActionException(403, "Only the owner can delete this league.");
        CheckWrite(await repository.DeleteAsync(id, userId, ct));
    }
    public async Task LeaveAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var league = await Member(userId, id, ct);
        if (league.OwnerId == userId)
            throw new LeagueActionException(400, "The owner cannot leave their own league.");
        CheckWrite(await repository.LeaveAsync(id, userId, ct));
    }
    public async Task RemoveMemberAsync(Guid userId, Guid id, Guid memberId, CancellationToken ct)
    {
        var league = await Member(userId, id, ct);
        if (league.OwnerId != userId)
            throw new LeagueActionException(403, "Only the owner can remove league members.");
        if (memberId == league.OwnerId)
            throw new LeagueActionException(400, "The league owner cannot be removed.");
        CheckWrite(await repository.RemoveMemberAsync(id, userId, memberId, ct));
    }
    public async Task<LeagueAccessDto> RotateCodeAsync(Guid userId,Guid id,CancellationToken ct)
    {
        var league=await Member(userId,id,ct);
        if(league.OwnerId!=userId)throw new LeagueActionException(403,"Only the owner can manage invitations.");
        var code=codes.Generate();var result=await repository.RotateCodeAsync(id,userId,codes.Hash(code),ct);
        CheckWrite(result);
        return new(await GetAsync(userId,id,ct),code);
    }
    public async Task<LeagueDto> UpdateGamesAsync(Guid userId,Guid id,UpdateLeagueGamesRequest request,CancellationToken ct)
    {
        var league=await Member(userId,id,ct);
        if(league.OwnerId!=userId)throw new LeagueActionException(403,"Only the owner can choose league games.");
        CheckWrite(await repository.UpdateGamesAsync(id,userId,ValidateGames(request.Games),ct));
        return await GetAsync(userId,id,ct);
    }
    private static void CheckWrite(LeagueWriteResult result)
    {
        if(result==LeagueWriteResult.Applied)return;
        throw result switch {
            LeagueWriteResult.InvalidMember=>new LeagueActionException(400,"Choose another active, confirmed member of this league."),
            LeagueWriteResult.Forbidden=>new LeagueActionException(403,"Only the league owner can do this."),
            _=>new LeagueActionException(404,"League not found.")
        };
    }
    public static string[] ValidateGames(string[]? games)
    {
        if(games is null || games.Length is <1 or >7 || games.Any(g=>g is null || !GameAuditCatalog.Games.Any(x=>x.Game==g)) || games.Distinct().Count()!=games.Length)
            throw new ArgumentException("Choose between one and seven different games.");
        return games;
    }
    public async Task<LeagueMembersDto> MembersAsync(Guid userId,Guid id,int page,CancellationToken ct)
    {
        Page(page);var league=await Member(userId,id,ct);var members=await repository.GetMembersAsync(id,ct);
        var pages=Math.Max(1,(int)Math.Ceiling(members.Count/(double)PageSize));page=Math.Min(page,pages);
        return new(members.OrderBy(m=>m.JoinedAtUtc).ThenBy(m=>m.UserId).Skip((page-1)*PageSize).Take(PageSize)
            .Select(m=>new LeagueMemberDto(m.DisplayName,m.UserId==league.OwnerId,m.UserId==userId,DateOnly.FromDateTime(m.JoinedAtUtc),LeagueParticipation.FromDate(league.CreatedAtUtc,m.JoinedAtUtc),league.OwnerId==userId?m.UserId:null)).ToArray(),page,pages,members.Count);
    }
    public async Task<LeaderboardDto> LeaderboardAsync(Guid userId,Guid id,string period,string game,int page,CancellationToken ct)
    {
        Page(page);var league=await Member(userId,id,ct);
        if(!LeaderboardService.Periods.Contains(period))throw new ArgumentException("Unknown leaderboard period.");
        if(game!="all"&&!league.Games.Any(g=>g.Game==game))throw new ArgumentException("This game is not part of the league.");
        var today=Today;var starts=DateOnly.FromDateTime(league.CreatedAtUtc);
        var from=period switch {"today"=>today,"week"=>today.AddDays(-(((int)today.DayOfWeek+6)%7)),"month"=>new DateOnly(today.Year,today.Month,1),_=>starts};
        if(from<starts)from=starts;
        var aggregates=await scores.GetLeagueScoresAsync(id,from,today.AddDays(1),game=="all"?null:game,ct);
        var members=await repository.GetMembersAsync(id,ct);
        var byUser=aggregates.ToDictionary(x=>x.UserId);
        var ordered=members.Select(m=>byUser.GetValueOrDefault(m.UserId)??new LeaderboardAggregate(m.UserId,m.DisplayName,0,0,0,0,null))
            .OrderByDescending(x=>x.Score).ThenBy(x=>x.DisplayName,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.UserId).ToList();
        var entries=new List<LeaderboardEntryDto>();var rank=0;
        for(var i=0;i<ordered.Count;i++) {var row=ordered[i];if(i==0||ordered[i-1].Score!=row.Score)rank=i+1;
            entries.Add(new(rank,row.DisplayName,row.Score,row.GamesPlayed,row.CompletedGames,row.PerfectGames,row.UserId==userId));}
        var days=Math.Max(0,today.DayNumber-from.DayNumber+1);
        var selected=league.Games.Where(x=>game=="all"||x.Game==game).Select(x=>x.Game).ToList();
        var max=selected.Sum(g=>g==HigherLowerRules.Game?Math.Max(0,today.DayNumber-(from>HigherLowerRules.RankedFromDate?from:HigherLowerRules.RankedFromDate).DayNumber+1)*100:days*100);
        var totalPages=Math.Max(1,(int)Math.Ceiling(entries.Count/(double)PageSize));page=Math.Min(page,totalPages);
        return new(period,game,from,today,max,entries.Skip((page-1)*PageSize).Take(PageSize).ToList(),entries.FirstOrDefault(x=>x.IsCurrentUser),page,PageSize,entries.Count,totalPages);
    }
}
