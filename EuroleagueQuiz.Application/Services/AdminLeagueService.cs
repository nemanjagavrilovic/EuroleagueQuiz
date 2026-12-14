using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
namespace EuroleagueQuiz.Application.Services;
public sealed class AdminLeagueService(IAdminLeagueRepository repository)
{
    private async Task RequireAdmin(Guid id,CancellationToken ct)
    { if(id==Guid.Empty||!await repository.IsActiveAdminAsync(id,ct))throw new LeagueActionException(403,"An active administrator account is required."); }
    public async Task<AdminLeaguePageDto> GetAsync(Guid adminId,string? search,int page,CancellationToken ct)
    {
        await RequireAdmin(adminId,ct);search=search?.Trim()??"";
        if(search.Length>100||page is <1 or >1000000)throw new ArgumentException("Invalid search or page.");
        return await repository.GetAsync(search,page,ct);
    }
    public async Task DeleteAsync(Guid adminId,Guid leagueId,CancellationToken ct)
    {
        await RequireAdmin(adminId,ct);
        var result=await repository.DeleteAsync(adminId,leagueId,ct);
        if(result==LeagueWriteResult.Forbidden)throw new LeagueActionException(403,"An active administrator account is required.");
        if(result!=LeagueWriteResult.Applied)throw new LeagueActionException(404,"League not found.");
    }
}
