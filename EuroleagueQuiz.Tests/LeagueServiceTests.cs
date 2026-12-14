using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using EuroleagueQuiz.Api.Auditing;
using EuroleagueQuiz.Api.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using EuroleagueQuiz.Application.DTOs;
using EuroleagueQuiz.Application.Interfaces;
using EuroleagueQuiz.Application.Services;
using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Identity;
using EuroleagueQuiz.Infrastructure.Persistence;
using EuroleagueQuiz.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
namespace EuroleagueQuiz.Tests;

public sealed class LeagueServiceTests
{
    private static readonly Guid Owner=Guid.NewGuid(),Friend=Guid.NewGuid(),Stranger=Guid.NewGuid();
    private static readonly DateOnly Today=new(2026,12,14);
    private static readonly DateTime Now=new(2026,12,14,12,0,0,DateTimeKind.Utc);
    private static (LeagueService Service,MemoryRepository Repo,MemoryScores Scores) Setup()
    {var repo=new MemoryRepository();var scores=new MemoryScores();return(new(repo,scores,new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance),repo,scores);}
    [Fact]
    public async Task Create_starts_today_and_stores_only_hashed_code()
    {
        var (service,repo,_)=Setup();var result=await service.CreateAsync(Owner,new("  Hoop Club  ",["grid","higher-lower"]),default);
        var stored=repo.Leagues.Single();Assert.Equal("Hoop Club",stored.Name);Assert.NotEqual(result.AccessCode,stored.AccessCodeHash);
        Assert.Equal(Today,stored.StartsOn);Assert.Equal(DateTimeKind.Utc,stored.CreatedAtUtc.Kind);
        var member=repo.Members.Single();Assert.Equal(Owner,member.UserId);Assert.Equal(stored.StartsOn,member.EligibleFrom);
        Assert.True(result.League.IsOwner);Assert.Equal(2,result.League.Games.Count);Assert.DoesNotContain("AccessCodeHash",System.Text.Json.JsonSerializer.Serialize(result));
    }
    [Fact]
    public async Task Legacy_schedule_requests_no_longer_delay_scoring()
    {var (service,_,_)=Setup();var result=await service.CreateAsync(Owner,new("Club",["grid"],"next-monday"),default);Assert.Equal(Today,result.League.StartsOn);}
    [Theory]
    [InlineData("")] [InlineData("ab")] [InlineData("Club\nName")]
    public async Task Invalid_names_are_rejected(string name)
    {var (service,repo,_)=Setup();await Assert.ThrowsAsync<ArgumentException>(()=>service.CreateAsync(Owner,new(name,["grid"]),default));Assert.Empty(repo.Leagues);}
    [Fact]
    public void Games_require_a_nonempty_valid_unique_subset()
    {
        foreach(var games in new string[][]{[],["grid","grid"],["unknown"],[null!]})Assert.Throws<ArgumentException>(()=>LeagueService.ValidateGames(games));
        Assert.Throws<ArgumentException>(()=>LeagueService.ValidateGames(null));
        Assert.Equal(7,LeagueService.ValidateGames(["grid","team-history","missing-club","career-order","mystery-player","five-player","higher-lower"]).Length);
    }
    [Fact]
    public async Task Link_alone_wrong_code_and_unknown_league_never_add_members()
    {
        var (service,repo,_)=Setup();var created=await service.CreateAsync(Owner,new("Club",["grid"]),default);
        foreach(var code in new[]{"","AAAAAAAAAAAA","bad"}){var e=await Assert.ThrowsAsync<LeagueActionException>(()=>service.JoinAsync(Friend,created.League.Id,new(code),default));Assert.Equal(400,e.StatusCode);}
        var missing=await Assert.ThrowsAsync<LeagueActionException>(()=>service.JoinAsync(Friend,Guid.NewGuid(),new(created.AccessCode),default));Assert.Equal(400,missing.StatusCode);
        Assert.Single(repo.Members);
    }
    [Fact]
    public async Task Members_can_join_multiple_leagues_and_retry_without_duplicate_membership()
    {
        var (service,repo,_)=Setup();var a=await service.CreateAsync(Owner,new("Club A",["grid"]),default);var b=await service.CreateAsync(Owner,new("Club B",["five-player"]),default);
        await service.JoinAsync(Friend,a.League.Id,new(a.AccessCode.ToLowerInvariant()),default);await service.JoinAsync(Friend,b.League.Id,new(b.AccessCode),default);
        await service.JoinAsync(Friend,a.League.Id,new(a.AccessCode),default);
        Assert.Equal(2,repo.Members.Count(m=>m.UserId==Friend));Assert.Equal(2,(await service.ListAsync(Friend,1,default)).TotalCount);
        Assert.All(repo.Members.Where(m=>m.UserId==Friend),m=>Assert.Equal(Today,m.EligibleFrom));
    }
    [Fact]
    public async Task Rotation_during_join_is_rejected_and_does_not_add_a_member()
    {
        var (service,repo,_)=Setup();var league=await service.CreateAsync(Owner,new("Club",["grid"]),default);repo.JoinResult=LeagueWriteResult.CodeChanged;
        var e=await Assert.ThrowsAsync<LeagueActionException>(()=>service.JoinAsync(Friend,league.League.Id,new(league.AccessCode),default));Assert.Equal(400,e.StatusCode);Assert.Single(repo.Members);
    }
    [Fact]
    public async Task Nonmembers_cannot_read_private_details_members_or_scores()
    {
        var (service,_,scores)=Setup();var league=await service.CreateAsync(Owner,new("Club",["grid"]),default);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.GetAsync(Stranger,league.League.Id,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.MembersAsync(Stranger,league.League.Id,1,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaderboardAsync(Stranger,league.League.Id,"today","all",1,default))).StatusCode);Assert.Equal(0,scores.Calls);
    }
    [Fact]
    public async Task Only_owner_can_rotate_codes_or_change_games()
    {
        var (service,repo,_)=Setup();var league=await service.CreateAsync(Owner,new("Club",["grid"]),default);await service.JoinAsync(Friend,league.League.Id,new(league.AccessCode),default);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.RotateCodeAsync(Friend,league.League.Id,default))).StatusCode);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.UpdateGamesAsync(Friend,league.League.Id,new(["five-player"]),default))).StatusCode);
        Assert.Equal("grid",repo.Leagues.Single().Games.Single().Game);
    }
    [Fact]
    public async Task Owner_can_change_games_after_start_without_changing_other_leagues()
    {
        var (service,repo,_)=Setup();var a=await service.CreateAsync(Owner,new("Club A",["grid"]),default);var b=await service.CreateAsync(Owner,new("Club B",["grid"]),default);
        repo.Leagues[0].StartsOn=Today.AddDays(-5);
        var changed=await service.UpdateGamesAsync(Owner,a.League.Id,new(["five-player","higher-lower"]),default);
        Assert.True(changed.CanEditGames);Assert.Equal(new[]{"five-player","higher-lower"},changed.Games);
        Assert.Equal("grid",(await service.GetAsync(Owner,b.League.Id,default)).Games.Single());
    }
    [Fact]
    public async Task League_table_includes_zero_scores_and_ranks_equal_points_together()
    {
        var (service,repo,scores)=Setup();var league=await service.CreateAsync(Owner,new("Club",["grid","higher-lower"]),default);
        await service.JoinAsync(Friend,league.League.Id,new(league.AccessCode),default);await service.JoinAsync(Stranger,league.League.Id,new(league.AccessCode),default);
        repo.Leagues[0].CreatedAtUtc=Now.AddDays(-2);
        scores.Rows=[new(Owner,"Owner",80,4,4,0,Now),new(Friend,"Friend",80,1,1,0,Now.AddHours(-1))];
        var board=await service.LeaderboardAsync(Owner,league.League.Id,"month","all",1,default);
        Assert.Equal(3,board.Entries.Count);Assert.Equal(new[]{1,1,3},board.Entries.Select(x=>x.Rank));Assert.Equal(0,board.Entries[^1].Score);
        Assert.Equal(league.League.Id,scores.LeagueId);Assert.Equal(Today.AddDays(-2),scores.From);Assert.True(board.CurrentUser!.IsCurrentUser);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.LeaderboardAsync(Owner,league.League.Id,"today","five-player",1,default));
    }
    [Fact]
    public async Task Inactive_accounts_are_denied_before_any_private_read()
    {var (service,repo,_)=Setup();repo.Active=false;Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.ListAsync(Owner,1,default))).StatusCode);}
    [Fact]
    public void Access_codes_are_random_salted_and_cannot_be_verified_with_another_code()
    {
        var codes=new LeagueAccessCodes();var code=codes.Generate();var hash=codes.Hash(code);
        Assert.Equal(6,code.Length);Assert.All(code,c=>Assert.True(char.IsAsciiLetterOrDigit(c)));Assert.NotEqual(code,codes.Generate());
        Assert.NotEqual(hash,codes.Hash(code));Assert.True(codes.Verify(hash,code));Assert.False(codes.Verify(hash,"AAAAAAAAAAAA"));
    }
    [Fact]
    public void Membership_schema_allows_many_leagues_per_user_and_indexes_the_lookup()
    {
        using var db=new EuroleagueDbContext(new DbContextOptionsBuilder<EuroleagueDbContext>().UseNpgsql("Host=localhost;Database=translation_only;Username=test;Password=test").Options);
        var model=db.Model.FindEntityType(typeof(LeagueMember))!;
        Assert.Equal(new[]{"LeagueId","UserId"},model.FindPrimaryKey()!.Properties.Select(p=>p.Name));
        Assert.DoesNotContain(model.GetIndexes(),i=>i.IsUnique&&i.Properties.Count==1&&i.Properties[0].Name=="UserId");
        Assert.Contains(model.GetIndexes(),i=>i.Properties.Select(p=>p.Name).SequenceEqual(new[]{"UserId","LeagueId"}));
        Assert.Equal("timestamp with time zone",db.Model.FindEntityType(typeof(League))!.FindProperty("CreatedAtUtc")!.GetColumnType());
    }
    [Fact]
    public void League_score_filters_translate_to_postgresql_and_require_membership_game_and_eligibility_date()
    {
        using var db=new EuroleagueDbContext(new DbContextOptionsBuilder<EuroleagueDbContext>().UseNpgsql("Host=localhost;Database=translation_only;Username=test;Password=test").Options);
        var id=Guid.NewGuid();
        var queries=new[]{LeagueScoringQueries.Grid(db.DailyGridAttempts.Where(x=>x.LeaderboardEligible&&x.UserId!=null),db,id).ToQueryString(),
            LeagueScoringQueries.Games(db.DailyGameAttempts.Where(x=>x.LeaderboardEligible&&x.UserId!=null),db,id).ToQueryString()};
        foreach(var sql in queries){Assert.Contains("EXISTS",sql);Assert.Contains("LeagueMembers",sql);Assert.Contains("LeagueGames",sql);Assert.Contains("JoinedAtUtc",sql);Assert.Contains("AT TIME ZONE",sql);Assert.Contains("UTC",sql);Assert.DoesNotContain("EligibleFrom",sql);Assert.Contains("LeaderboardEligible",sql);}
    }

    [Fact]
    public async Task Rotated_codes_reject_old_invitations_and_existing_members_keep_access()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new LeagueAccessCodes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var league=await service.CreateAsync(Owner,new("Club",["grid"]),default);
        await service.JoinAsync(Friend,league.League.Id,new(league.AccessCode),default);
        var rotated=await service.RotateCodeAsync(Owner,league.League.Id,default);
        Assert.NotEqual(league.AccessCode,rotated.AccessCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.JoinAsync(Stranger,league.League.Id,new(league.AccessCode),default))).StatusCode);
        Assert.Equal(league.League.Id,(await service.GetAsync(Friend,league.League.Id,default)).Id);
        await service.JoinAsync(Stranger,league.League.Id,new(rotated.AccessCode),default);
        Assert.Equal(3,repo.Members.Count);
    }
    [Fact]
    public void Prepared_migration_matches_the_current_model_without_connecting_to_a_database()
    {
        using var db=new EuroleagueDbContext(new DbContextOptionsBuilder<EuroleagueDbContext>().UseNpgsql("Host=localhost;Database=offline_model_check;Username=unused;Password=unused").Options);
        Assert.False(db.Database.HasPendingModelChanges());
    }
    [Fact]
    public async Task Controller_audits_metadata_only_and_never_returns_hashes_in_private_details()
    {
        var (service,repo,_)=Setup();var audit=new CaptureAudit();var controller=new LeaguesController(service,audit)
        {ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Owner.ToString())],"Test"))}}};
        var created=Assert.IsType<ObjectResult>(await controller.Create(new("Club",["grid"]),default));Assert.Equal(201,created.StatusCode);
        var access=Assert.IsType<LeagueAccessDto>(created.Value);
        Assert.Equal("League.Created",audit.Events.Single().Action);Assert.Null(audit.Events.Single().Details);
        var details=Assert.IsType<OkObjectResult>(await controller.Get(access.League.Id,default));
        var json=System.Text.Json.JsonSerializer.Serialize(details.Value);
        Assert.DoesNotContain(access.AccessCode,json);Assert.DoesNotContain(repo.Leagues.Single().AccessCodeHash,json);
        controller.HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Friend.ToString())],"Test"));
        var denied=Assert.IsType<ObjectResult>(await controller.Join(access.League.Id,new("AAAAAAAAAAAA"),default));Assert.Equal(400,denied.StatusCode);
        var metadata=System.Text.Json.JsonSerializer.Serialize(audit.Events.Select(e=>e.Details));Assert.DoesNotContain("AAAAAAAAAAAA",metadata);Assert.DoesNotContain(access.AccessCode,metadata);
    }
    private sealed class CaptureAudit:IAuditLogWriter
    {
        public readonly List<(string Action,object? Details)> Events=[];
        public Task WriteAsync(string action,string result,string? entityType=null,string? entityId=null,object? details=null,Guid? actorUserId=null,string? actorType=null,CancellationToken cancellationToken=default)
        {Events.Add((action,details));return Task.CompletedTask;}
    }
    [Fact]
    public async Task Existing_deferred_dates_do_not_delay_a_member_or_the_league_board()
    {
        var (service,repo,scores)=Setup();var created=await service.CreateAsync(Owner,new("Club",["grid"]),default);
        repo.Leagues[0].StartsOn=Today.AddDays(7);repo.Members[0].EligibleFrom=Today.AddDays(7);
        var details=await service.GetAsync(Owner,created.League.Id,default);
        Assert.Equal(Today,details.StartsOn);Assert.Equal(Today,details.EligibleFrom);
        Assert.Equal(Today,(await service.ListAsync(Owner,1,default)).Items.Single().EligibleFrom);
        await service.LeaderboardAsync(Owner,created.League.Id,"all-time","all",1,default);Assert.Equal(Today,scores.From);
    }
    [Fact]
    public async Task Existing_twelve_character_codes_keep_working_until_owner_rotates_them()
    {
        var (service,repo,_)=Setup();var created=await service.CreateAsync(Owner,new("Club",["grid"]),default);
        const string legacy="ABCDEFGH2345";repo.Leagues[0].AccessCodeHash="hash:"+legacy;
        await service.JoinAsync(Friend,created.League.Id,new(legacy.ToLowerInvariant()),default);
        Assert.Equal(Today,repo.Members.Single(m=>m.UserId==Friend).EligibleFrom);
        var rotated=await service.RotateCodeAsync(Owner,created.League.Id,default);Assert.Equal(6,rotated.AccessCode.Length);
        await Assert.ThrowsAsync<LeagueActionException>(()=>service.JoinAsync(Stranger,created.League.Id,new(legacy),default));
    }
    [Fact]
    public void Participation_includes_the_join_day_but_not_earlier_days()
    {
        Assert.Equal(Today,LeagueParticipation.FromDate(Now.AddDays(-7),Now));
        Assert.Equal(Today,LeagueParticipation.FromDate(Now,Now.AddHours(8)));
        Assert.Equal(Today.AddDays(1),LeagueParticipation.FromDate(Now,Now.AddDays(1)));
    }
    [Fact]
    public async Task Owner_can_remove_a_member_from_only_the_selected_league()
    {
        var repo=new MemoryRepository();var scores=new MemoryScores();var service=new LeagueService(repo,scores,new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var first=await service.CreateAsync(Owner,new("First league",["grid"]),default);
        var second=await service.CreateAsync(Owner,new("Second league",["grid"]),default);
        await service.JoinAsync(Friend,first.League.Id,new(first.AccessCode),default);
        await service.JoinAsync(Friend,second.League.Id,new(second.AccessCode),default);
        scores.Rows=[new(Friend,"Friend",80,1,1,0,Now)];
        Assert.Equal(2,(await service.LeaderboardAsync(Owner,first.League.Id,"today","all",1,default)).TotalEntries);
        await service.RemoveMemberAsync(Owner,first.League.Id,Friend,default);
        Assert.Equal(1,(await service.MembersAsync(Owner,first.League.Id,1,default)).TotalCount);
        var board=await service.LeaderboardAsync(Owner,first.League.Id,"today","all",1,default);
        Assert.DoesNotContain(board.Entries,e=>e.DisplayName=="Friend");
        Assert.Equal(2,(await service.MembersAsync(Owner,second.League.Id,1,default)).TotalCount);
        Assert.Equal(80,Assert.Single(scores.Rows).Score);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.GetAsync(Friend,first.League.Id,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaderboardAsync(Friend,first.League.Id,"today","all",1,default))).StatusCode);
    }

    [Fact]
    public async Task Members_cannot_remove_others_and_owner_cannot_remove_self()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.RemoveMemberAsync(Friend,access.League.Id,Owner,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.RemoveMemberAsync(Stranger,access.League.Id,Friend,default))).StatusCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.RemoveMemberAsync(Owner,access.League.Id,Owner,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.RemoveMemberAsync(Owner,access.League.Id,Stranger,default))).StatusCode);
        Assert.Equal(2,repo.Members.Count);
        Assert.All((await service.MembersAsync(Owner,access.League.Id,1,default)).Items,m=>Assert.NotNull(m.UserId));
        Assert.All((await service.MembersAsync(Friend,access.League.Id,1,default)).Items,m=>Assert.Null(m.UserId));
    }

    [Fact]
    public async Task Removing_a_member_is_audited_with_the_target_user_id()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        var audit=new CaptureAudit();var controller=new LeaguesController(service,audit)
        {ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Owner.ToString())],"Test"))}}};
        Assert.IsType<OkObjectResult>(await controller.RemoveMember(access.League.Id,Friend,default));
        var entry=Assert.Single(audit.Events);
        Assert.Equal("League.MemberRemoved",entry.Action);
        Assert.Contains(Friend.ToString(),System.Text.Json.JsonSerializer.Serialize(entry.Details));
    }

    [Fact]
    public async Task Leaving_removes_only_own_membership_and_access_while_preserving_scores_and_other_leagues()
    {
        var repo=new MemoryRepository();var scores=new MemoryScores();var service=new LeagueService(repo,scores,new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var first=await service.CreateAsync(Owner,new("First league",["grid"]),default);
        var second=await service.CreateAsync(Owner,new("Second league",["grid"]),default);
        await service.JoinAsync(Friend,first.League.Id,new(first.AccessCode),default);
        await service.JoinAsync(Friend,second.League.Id,new(second.AccessCode),default);
        scores.Rows=[new(Friend,"Friend",80,1,1,0,Now)];
        await service.LeaveAsync(Friend,first.League.Id,default);
        Assert.Equal(1,(await service.MembersAsync(Owner,first.League.Id,1,default)).TotalCount);
        Assert.DoesNotContain((await service.ListAsync(Friend,1,default)).Items,l=>l.Id==first.League.Id);
        Assert.Equal(second.League.Id,(await service.GetAsync(Friend,second.League.Id,default)).Id);
        Assert.Equal(80,Assert.Single(scores.Rows).Score);
        Assert.DoesNotContain((await service.LeaderboardAsync(Owner,first.League.Id,"today","all",1,default)).Entries,e=>e.DisplayName=="Friend");
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.GetAsync(Friend,first.League.Id,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.MembersAsync(Friend,first.League.Id,1,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaderboardAsync(Friend,first.League.Id,"today","all",1,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaveAsync(Friend,first.League.Id,default))).StatusCode);
    }

    [Fact]
    public async Task Owner_nonmember_and_inactive_accounts_cannot_leave()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        Assert.Equal(400,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaveAsync(Owner,access.League.Id,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaveAsync(Stranger,access.League.Id,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaveAsync(Friend,Guid.NewGuid(),default))).StatusCode);
        repo.Active=false;
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaveAsync(Friend,access.League.Id,default))).StatusCode);
        Assert.Equal(2,repo.Members.Count);
    }

    [Fact]
    public async Task Leave_endpoint_uses_the_authenticated_user_and_records_audit_event()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        var audit=new CaptureAudit();var controller=new LeaguesController(service,audit)
        {ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Owner.ToString())],"Test"))}}};
        Assert.Equal(400,Assert.IsType<ObjectResult>(await controller.Leave(access.League.Id,default)).StatusCode);
        Assert.Equal(2,repo.Members.Count);
        controller.HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Friend.ToString())],"Test"));
        Assert.IsType<OkObjectResult>(await controller.Leave(access.League.Id,default));
        Assert.All(audit.Events,e=>Assert.Equal("League.Left",e.Action));
        Assert.Equal(2,audit.Events.Count);
        Assert.Equal(Owner,Assert.Single(repo.Members).UserId);
    }

    [Fact]
    public async Task Deleting_a_league_removes_all_its_memberships_but_preserves_other_leagues_and_scores()
    {
        var repo=new MemoryRepository();var scores=new MemoryScores();var service=new LeagueService(repo,scores,new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var first=await service.CreateAsync(Owner,new("First league",["grid"]),default);
        var second=await service.CreateAsync(Owner,new("Second league",["grid"]),default);
        await service.JoinAsync(Friend,first.League.Id,new(first.AccessCode),default);
        await service.JoinAsync(Friend,second.League.Id,new(second.AccessCode),default);
        scores.Rows=[new(Friend,"Friend",80,1,1,0,Now)];
        await service.DeleteAsync(Owner,first.League.Id,default);
        Assert.DoesNotContain(repo.Leagues,l=>l.Id==first.League.Id);
        Assert.DoesNotContain(repo.Members,m=>m.LeagueId==first.League.Id);
        Assert.Equal(2,(await service.MembersAsync(Owner,second.League.Id,1,default)).TotalCount);
        Assert.Equal(80,Assert.Single(scores.Rows).Score);
        Assert.Single((await service.ListAsync(Friend,1,default)).Items);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.GetAsync(Owner,first.League.Id,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.GetAsync(Friend,first.League.Id,default))).StatusCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.JoinAsync(Stranger,first.League.Id,new(first.AccessCode),default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.DeleteAsync(Owner,first.League.Id,default))).StatusCode);
    }

    [Fact]
    public async Task Nonowners_and_inactive_accounts_cannot_delete_a_league()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.DeleteAsync(Friend,access.League.Id,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.DeleteAsync(Stranger,access.League.Id,default))).StatusCode);
        repo.Active=false;
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.DeleteAsync(Owner,access.League.Id,default))).StatusCode);
        Assert.Single(repo.Leagues);Assert.Equal(2,repo.Members.Count);
    }

    [Fact]
    public async Task Delete_endpoint_enforces_ownership_and_audits_the_action()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        var audit=new CaptureAudit();var controller=new LeaguesController(service,audit)
        {ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Friend.ToString())],"Test"))}}};
        Assert.Equal(403,Assert.IsType<ObjectResult>(await controller.Delete(access.League.Id,default)).StatusCode);
        Assert.Single(repo.Leagues);
        controller.HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Owner.ToString())],"Test"));
        Assert.IsType<OkObjectResult>(await controller.Delete(access.League.Id,default));
        Assert.All(audit.Events,e=>Assert.Equal("League.Deleted",e.Action));Assert.Equal(2,audit.Events.Count);
        Assert.Empty(repo.Leagues);Assert.Empty(repo.Members);
    }

    [Fact]
    public void League_deletion_cascades_only_to_league_games_and_members_not_users_or_attempts()
    {
        using var db=new EuroleagueDbContext(new DbContextOptionsBuilder<EuroleagueDbContext>().UseNpgsql("Host=localhost;Database=offline_model_check;Username=unused;Password=unused").Options);
        var league=db.Model.FindEntityType(typeof(League))!;
        var dependents=league.GetReferencingForeignKeys().ToArray();
        Assert.Equal(2,dependents.Length);
        Assert.All(dependents,fk=>Assert.Equal(DeleteBehavior.Cascade,fk.DeleteBehavior));
        Assert.Contains(dependents,fk=>fk.DeclaringEntityType.ClrType==typeof(LeagueGame));
        Assert.Contains(dependents,fk=>fk.DeclaringEntityType.ClrType==typeof(LeagueMember));
        Assert.All(league.GetForeignKeys(),fk=>Assert.Equal(DeleteBehavior.Restrict,fk.DeleteBehavior));
    }

    [Fact]
    public async Task Owner_can_rename_league_without_changing_invites_games_members_or_scores()
    {
        var repo=new MemoryRepository();var scores=new MemoryScores();var service=new LeagueService(repo,scores,new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("Original",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        var hash=repo.Leagues.Single().AccessCodeHash;
        scores.Rows=[new(Friend,"Friend",80,1,1,0,Now)];
        var result=await service.UpdateNameAsync(Owner,access.League.Id,new("  New club name  "),default);
        Assert.Equal("New club name",result.Name);Assert.Equal(access.League.Id,result.Id);
        Assert.Equal(hash,repo.Leagues.Single().AccessCodeHash);
        Assert.Equal(new[]{"grid"},result.Games);Assert.Equal(2,result.MemberCount);
        Assert.Equal("New club name",(await service.GetAsync(Friend,result.Id,default)).Name);
        Assert.Equal("New club name",Assert.Single((await service.ListAsync(Owner,1,default)).Items).Name);
        Assert.Equal(80,Assert.Single(scores.Rows).Score);
    }
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ab")]
    [InlineData("Bad\nname")]
    public async Task Invalid_rename_preserves_original_name(string name)
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("Original",["grid"]),default);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.UpdateNameAsync(Owner,access.League.Id,new(name),default));
        await Assert.ThrowsAsync<ArgumentException>(()=>service.UpdateNameAsync(Owner,access.League.Id,new(new string('a',61)),default));
        Assert.Equal("Original",repo.Leagues.Single().Name);
    }
    [Fact]
    public async Task Renaming_requires_an_active_owner_and_is_audited()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("Original",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.UpdateNameAsync(Friend,access.League.Id,new("Other"),default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.UpdateNameAsync(Stranger,access.League.Id,new("Other"),default))).StatusCode);
        repo.Active=false;
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.UpdateNameAsync(Owner,access.League.Id,new("Other"),default))).StatusCode);
        repo.Active=true;
        var audit=new CaptureAudit();var controller=new LeaguesController(service,audit)
        {ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Owner.ToString())],"Test"))}}};
        var response=Assert.IsType<OkObjectResult>(await controller.UpdateName(access.League.Id,new("New name"),default));
        Assert.Equal("New name",Assert.IsType<LeagueDto>(response.Value).Name);
        Assert.Equal("League.Renamed",Assert.Single(audit.Events).Action);
    }

    [Fact]
    public async Task Transfer_preserves_memberships_scores_and_invites_and_previous_owner_can_leave()
    {
        var repo=new MemoryRepository();var scores=new MemoryScores();var service=new LeagueService(repo,scores,new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        var memberships=repo.Members.Select(m=>(m.UserId,m.JoinedAtUtc,m.EligibleFrom)).ToArray();
        var hash=repo.Leagues.Single().AccessCodeHash;scores.Rows=[new(Friend,"Friend",80,1,1,0,Now)];
        var result=await service.TransferOwnershipAsync(Owner,access.League.Id,new(Friend),default);
        Assert.False(result.IsOwner);Assert.False(result.CanEditGames);Assert.Equal(2,result.MemberCount);
        Assert.True((await service.GetAsync(Friend,access.League.Id,default)).IsOwner);
        Assert.Equal(memberships,repo.Members.Select(m=>(m.UserId,m.JoinedAtUtc,m.EligibleFrom)).ToArray());
        Assert.Equal(hash,repo.Leagues.Single().AccessCodeHash);Assert.Equal(80,Assert.Single(scores.Rows).Score);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.DeleteAsync(Owner,access.League.Id,default))).StatusCode);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.RotateCodeAsync(Owner,access.League.Id,default))).StatusCode);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.UpdateNameAsync(Owner,access.League.Id,new("Changed"),default))).StatusCode);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.UpdateGamesAsync(Owner,access.League.Id,new(["grid"]),default))).StatusCode);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.RemoveMemberAsync(Owner,access.League.Id,Friend,default))).StatusCode);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.TransferOwnershipAsync(Owner,access.League.Id,new(Owner),default))).StatusCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.LeaveAsync(Friend,access.League.Id,default))).StatusCode);
        Assert.Equal("New name",(await service.UpdateNameAsync(Friend,access.League.Id,new("New name"),default)).Name);
        await service.LeaveAsync(Owner,access.League.Id,default);
        Assert.Equal(Friend,Assert.Single(repo.Members).UserId);Assert.Single(repo.Leagues);
    }

    [Fact]
    public async Task Ownership_transfer_requires_current_owner_and_another_active_member()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        Assert.Equal(403,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.TransferOwnershipAsync(Friend,access.League.Id,new(Owner),default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.TransferOwnershipAsync(Stranger,access.League.Id,new(Friend),default))).StatusCode);
        foreach(var target in new[]{Guid.Empty,Owner,Stranger})
            Assert.Equal(400,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.TransferOwnershipAsync(Owner,access.League.Id,new(target),default))).StatusCode);
        repo.InactiveUsers.Add(Friend);
        Assert.Equal(400,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.TransferOwnershipAsync(Owner,access.League.Id,new(Friend),default))).StatusCode);
        Assert.Equal(Owner,repo.Leagues.Single().OwnerId);Assert.Equal(2,repo.Members.Count);
    }

    [Theory]
    [InlineData(LeagueWriteResult.Forbidden,403)]
    [InlineData(LeagueWriteResult.InvalidMember,400)]
    public async Task Transfer_rechecks_failed_repository_preconditions(LeagueWriteResult result,int status)
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);repo.TransferResult=result;
        Assert.Equal(status,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.TransferOwnershipAsync(Owner,access.League.Id,new(Friend),default))).StatusCode);
        Assert.Equal(Owner,repo.Leagues.Single().OwnerId);
    }

    [Fact]
    public async Task Ownership_transfer_endpoint_audits_previous_and_new_owner()
    {
        var repo=new MemoryRepository();var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),new OwnershipEmails(),NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("League",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        var audit=new CaptureAudit();var controller=new LeaguesController(service,audit)
        {ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Owner.ToString())],"Test"))}}};
        var response=Assert.IsType<OkObjectResult>(await controller.TransferOwnership(access.League.Id,new(Friend),default));
        Assert.False(Assert.IsType<LeagueDto>(response.Value).IsOwner);
        var entry=Assert.Single(audit.Events);Assert.Equal("League.OwnershipTransferred",entry.Action);
        var json=System.Text.Json.JsonSerializer.Serialize(entry.Details);
        Assert.Contains(Owner.ToString(),json);Assert.Contains(Friend.ToString(),json);Assert.DoesNotContain(access.AccessCode,json);
    }

    [Fact]
    public async Task Transfer_emails_only_the_new_owner_after_ownership_is_saved()
    {
        var repo=new MemoryRepository();var emails=new OwnershipEmails();
        var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),emails,NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("Hoop Club",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        await Assert.ThrowsAsync<LeagueActionException>(()=>service.TransferOwnershipAsync(Friend,access.League.Id,new(Owner),default));
        await Assert.ThrowsAsync<LeagueActionException>(()=>service.TransferOwnershipAsync(Owner,access.League.Id,new(Stranger),default));
        Assert.Empty(emails.Messages);
        emails.OnSend=()=>Assert.Equal(Friend,repo.Leagues.Single().OwnerId);
        await service.TransferOwnershipAsync(Owner,access.League.Id,new(Friend),default);
        var message=Assert.Single(emails.Messages);
        Assert.Equal($"{Friend}@example.invalid",message.To);Assert.Equal("Hoop Club",message.LeagueName);Assert.Equal(access.League.Id,message.LeagueId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_or_canceled_email_does_not_undo_successful_transfer(bool cancellation)
    {
        var repo=new MemoryRepository();var emails=new OwnershipEmails{Failure=cancellation?new OperationCanceledException():new InvalidOperationException("Email unavailable")};
        var service=new LeagueService(repo,new MemoryScores(),new Codes(),new Clock(),emails,NullLogger<LeagueService>.Instance);
        var access=await service.CreateAsync(Owner,new("Hoop Club",["grid"]),default);
        await service.JoinAsync(Friend,access.League.Id,new(access.AccessCode),default);
        var result=await service.TransferOwnershipAsync(Owner,access.League.Id,new(Friend),default);
        Assert.False(result.IsOwner);Assert.Equal(Friend,repo.Leagues.Single().OwnerId);Assert.Single(emails.Messages);
        await service.LeaveAsync(Owner,access.League.Id,default);
        Assert.Equal(Friend,Assert.Single(repo.Members).UserId);
    }

    private sealed class OwnershipEmails:ILeagueOwnershipEmailSender
    {
        public List<LeagueOwnershipEmail> Messages=[];public Action? OnSend;public Exception? Failure;
        public Task SendAsync(LeagueOwnershipEmail email,CancellationToken ct)
        {Messages.Add(email);OnSend?.Invoke();return Failure is null?Task.CompletedTask:Task.FromException(Failure);}
    }
    [Fact]
    public async Task Names_are_globally_unique_for_create_and_rename_ignoring_case_and_outer_spaces()
    {
        var (service,repo,_)=Setup();var first=await service.CreateAsync(Owner,new("Hoop Club",["grid"]),default);
        Assert.Equal(409,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.CreateAsync(Friend,new("  hoop club  ",["grid"]),default))).StatusCode);
        var second=await service.CreateAsync(Friend,new("Other league",["grid"]),default);
        Assert.Equal(409,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.UpdateNameAsync(Friend,second.League.Id,new("HOOP CLUB"),default))).StatusCode);
        Assert.Equal("Other league",(await service.GetAsync(Friend,second.League.Id,default)).Name);
        Assert.Equal("HOOP CLUB",(await service.UpdateNameAsync(Owner,first.League.Id,new("HOOP CLUB"),default)).Name);
        await service.DeleteAsync(Owner,first.League.Id,default);
        Assert.Equal("Hoop Club",(await service.UpdateNameAsync(Friend,second.League.Id,new("Hoop Club"),default)).Name);
    }
    [Fact]
    public async Task Database_name_conflicts_racing_with_prechecks_return_409_without_mutating_leagues()
    {
        var (service,repo,_)=Setup();var first=await service.CreateAsync(Owner,new("Original",["grid"]),default);repo.NameRace=true;
        Assert.Equal(409,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.CreateAsync(Friend,new("Fresh",["grid"]),default))).StatusCode);
        Assert.Equal(409,(await Assert.ThrowsAsync<LeagueActionException>(()=>service.UpdateNameAsync(Owner,first.League.Id,new("Fresh"),default))).StatusCode);
        Assert.Equal("Original",Assert.Single(repo.Leagues).Name);
    }
    [Fact]
    public void League_model_enforces_case_normalized_unique_names_in_postgresql()
    {
        using var db=new EuroleagueDbContext(new DbContextOptionsBuilder<EuroleagueDbContext>().UseNpgsql("Host=localhost;Database=offline;Username=unused;Password=unused").Options);
        var league=db.Model.FindEntityType(typeof(League))!;
        Assert.Equal("upper(btrim(\"Name\"))",league.FindProperty("NormalizedName")!.GetComputedColumnSql());
        Assert.Contains(league.GetIndexes(),i=>i.IsUnique&&i.Properties.Single().Name=="NormalizedName");
    }
    private sealed class Codes:ILeagueAccessCodes
    {public string Generate()=>"AB2CD3";public string Hash(string code)=>"hash:"+code;public bool Verify(string hash,string code)=>hash==Hash(code);}
    private sealed class Clock:TimeProvider {public override DateTimeOffset GetUtcNow()=>new(Now);}
    private sealed class MemoryScores:ILeaderboardRepository
    {
        public Guid LeagueId;public DateOnly From;public int Calls;public IReadOnlyList<LeaderboardAggregate> Rows=[];
        public Task<IReadOnlyList<LeaderboardAggregate>> GetScoresAsync(DateOnly? fromDate,DateOnly toDateExclusive,string? game,CancellationToken ct)=>throw new InvalidOperationException("League scores must not use the global board.");
        public Task<IReadOnlyList<LeaderboardAggregate>> GetLeagueScoresAsync(Guid leagueId,DateOnly fromDate,DateOnly toDateExclusive,string? game,CancellationToken ct){LeagueId=leagueId;From=fromDate;Calls++;return Task.FromResult(Rows);}
    }
    private sealed class MemoryRepository:ILeagueRepository
    {
        public readonly List<League> Leagues=[];public readonly List<LeagueMember> Members=[];public bool Active=true;public bool NameRace;public readonly HashSet<Guid> InactiveUsers=[];public LeagueWriteResult TransferResult=LeagueWriteResult.Applied;public LeagueWriteResult JoinResult=LeagueWriteResult.Applied;
        public Task<bool> IsNameTakenAsync(string name,Guid? exceptId,CancellationToken ct)=>Task.FromResult(Leagues.Any(l=>l.Id!=exceptId&&l.Name.Trim().ToUpperInvariant()==name.Trim().ToUpperInvariant()));
        public Task<LeagueEmailRecipient?> GetEmailRecipientAsync(Guid userId,CancellationToken ct)=>Task.FromResult<LeagueEmailRecipient?>(new($"{userId}@example.invalid","New owner"));
        public Task<bool> IsActiveUserAsync(Guid userId,CancellationToken ct)=>Task.FromResult(Active&&!InactiveUsers.Contains(userId));
        public Task<(IReadOnlyList<LeagueListItem> Items,int Total)> ListAsync(Guid userId,int page,int size,CancellationToken ct){var items=Leagues.Where(l=>Members.Any(m=>m.LeagueId==l.Id&&m.UserId==userId)).Select(l=>new LeagueListItem(l,Members.Count(m=>m.LeagueId==l.Id),LeagueParticipation.FromDate(l.CreatedAtUtc,Members.Single(m=>m.LeagueId==l.Id&&m.UserId==userId).JoinedAtUtc))).ToArray();return Task.FromResult(((IReadOnlyList<LeagueListItem>)items,items.Length));}
        public Task<League?> GetForMemberAsync(Guid id,Guid userId,CancellationToken ct)=>Task.FromResult(Leagues.Find(l=>l.Id==id&&Members.Any(m=>m.LeagueId==id&&m.UserId==userId)));
        public Task<League?> GetForJoinAsync(Guid id,CancellationToken ct)=>Task.FromResult(Leagues.Find(l=>l.Id==id));
        public Task<LeagueMember?> GetMembershipAsync(Guid id,Guid userId,CancellationToken ct)=>Task.FromResult(Members.Find(m=>m.LeagueId==id&&m.UserId==userId));
        public Task<int> MemberCountAsync(Guid id,CancellationToken ct)=>Task.FromResult(Members.Count(m=>m.LeagueId==id));
        public Task<IReadOnlyList<LeagueMemberInfo>> GetMembersAsync(Guid id,CancellationToken ct)=>Task.FromResult<IReadOnlyList<LeagueMemberInfo>>(Members.Where(m=>m.LeagueId==id).Select(m=>new LeagueMemberInfo(m.UserId,m.UserId==Owner?"Owner":m.UserId==Friend?"Friend":"Stranger",m.JoinedAtUtc,m.EligibleFrom)).ToArray());
        public Task AddAsync(League league,LeagueMember owner,CancellationToken ct){if(NameRace)throw new LeagueNameConflictException();Leagues.Add(league);Members.Add(owner);return Task.CompletedTask;}
        public Task<LeagueWriteResult> JoinAsync(Guid id,Guid userId,string expectedCodeHash,DateTime now,CancellationToken ct){if(JoinResult!=LeagueWriteResult.Applied)return Task.FromResult(JoinResult);var league=Leagues.Single(l=>l.Id==id);var from=LeagueParticipation.FromDate(league.CreatedAtUtc,now);Members.Add(new(){LeagueId=id,UserId=userId,JoinedAtUtc=now,EligibleFrom=from});return Task.FromResult(LeagueWriteResult.Applied);}
        public Task<LeagueWriteResult> TransferOwnershipAsync(Guid id,Guid ownerId,Guid newOwnerId,CancellationToken ct)
        {
            var league=Leagues.Single(l=>l.Id==id);
            if(league.OwnerId!=ownerId)return Task.FromResult(LeagueWriteResult.Forbidden);
            if(newOwnerId==ownerId||!Members.Any(m=>m.LeagueId==id&&m.UserId==newOwnerId)||InactiveUsers.Contains(newOwnerId))return Task.FromResult(LeagueWriteResult.InvalidMember);
            if(TransferResult!=LeagueWriteResult.Applied)return Task.FromResult(TransferResult);
            league.OwnerId=newOwnerId;return Task.FromResult(LeagueWriteResult.Applied);
        }
        public Task<LeagueWriteResult> UpdateNameAsync(Guid id,Guid ownerId,string name,CancellationToken ct)
        {
            var league=Leagues.Single(l=>l.Id==id);
            if(league.OwnerId!=ownerId)return Task.FromResult(LeagueWriteResult.Forbidden);
            if(NameRace)throw new LeagueNameConflictException();league.Name=name;return Task.FromResult(LeagueWriteResult.Applied);
        }
        public Task<LeagueWriteResult> DeleteAsync(Guid id,Guid ownerId,CancellationToken ct)
        {
            var league=Leagues.Find(l=>l.Id==id);
            if(league is null)return Task.FromResult(LeagueWriteResult.NotFound);
            if(league.OwnerId!=ownerId)return Task.FromResult(LeagueWriteResult.Forbidden);
            Members.RemoveAll(m=>m.LeagueId==id);league.Games.Clear();Leagues.Remove(league);
            return Task.FromResult(LeagueWriteResult.Applied);
        }
        public Task<LeagueWriteResult> LeaveAsync(Guid id,Guid userId,CancellationToken ct)
        {
            var league=Leagues.Single(l=>l.Id==id);
            if(league.OwnerId==userId)return Task.FromResult(LeagueWriteResult.Forbidden);
            return Task.FromResult(Members.RemoveAll(m=>m.LeagueId==id&&m.UserId==userId)>0?LeagueWriteResult.Applied:LeagueWriteResult.NotFound);
        }
        public Task<LeagueWriteResult> RemoveMemberAsync(Guid id,Guid ownerId,Guid memberId,CancellationToken ct)
        {
            var league=Leagues.Single(l=>l.Id==id);
            if(league.OwnerId!=ownerId||league.OwnerId==memberId)return Task.FromResult(LeagueWriteResult.Forbidden);
            var removed=Members.RemoveAll(m=>m.LeagueId==id&&m.UserId==memberId);
            return Task.FromResult(removed>0?LeagueWriteResult.Applied:LeagueWriteResult.NotFound);
        }
        public Task<LeagueWriteResult> RotateCodeAsync(Guid id,Guid ownerId,string hash,CancellationToken ct){Leagues.Single(l=>l.Id==id).AccessCodeHash=hash;return Task.FromResult(LeagueWriteResult.Applied);}
        public Task<LeagueWriteResult> UpdateGamesAsync(Guid id,Guid ownerId,IReadOnlyList<string> games,CancellationToken ct){Leagues.Single(l=>l.Id==id).Games=games.Select(g=>new LeagueGame{LeagueId=id,Game=g}).ToList();return Task.FromResult(LeagueWriteResult.Applied);}
    }
}
