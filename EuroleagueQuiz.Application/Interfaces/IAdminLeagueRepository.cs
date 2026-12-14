using EuroleagueQuiz.Application.DTOs;
namespace EuroleagueQuiz.Application.Interfaces;
public interface IAdminLeagueRepository
{
    Task<bool> IsActiveAdminAsync(Guid userId,CancellationToken ct);
    Task<AdminLeaguePageDto> GetAsync(string search,int page,CancellationToken ct);
    Task<LeagueWriteResult> DeleteAsync(Guid adminId,Guid leagueId,CancellationToken ct);
}
