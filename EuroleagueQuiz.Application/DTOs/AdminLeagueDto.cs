namespace EuroleagueQuiz.Application.DTOs;
public sealed record AdminLeagueDto(Guid Id,string Name,string OwnerName,bool OwnerDeleted,DateTime CreatedAtUtc,int MemberCount,IReadOnlyList<string> Games);
public sealed record AdminLeaguePageDto(IReadOnlyList<AdminLeagueDto> Items,int Page,int TotalPages,int TotalCount,
    int TotalLeagues,int UniqueMembers,int Memberships,int DeletedOwnerLeagues);
