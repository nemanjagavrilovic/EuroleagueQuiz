using EuroleagueQuiz.Domain.Entities;
using EuroleagueQuiz.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EuroleagueQuiz.Infrastructure.Persistence;

public sealed class EuroleagueDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public EuroleagueDbContext(DbContextOptions<EuroleagueDbContext> options) : base(options) { }

    public DbSet<PlayerSeasonStatistics> PlayerSeasonStatistics => Set<PlayerSeasonStatistics>();
    public DbSet<PlayerGuessEvent> PlayerGuessEvents => Set<PlayerGuessEvent>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Season> Seasons => Set<Season>();
    public DbSet<PlayerTeamSeason> PlayerTeamSeasons => Set<PlayerTeamSeason>();
    public DbSet<DataSyncRun> DataSyncRuns => Set<DataSyncRun>();
    public DbSet<DailyGridChallenge> DailyGridChallenges => Set<DailyGridChallenge>();
    public DbSet<DailyGridAttempt> DailyGridAttempts => Set<DailyGridAttempt>();
    public DbSet<GridScoringSchedule> GridScoringSchedules => Set<GridScoringSchedule>();
    public DbSet<DailyGameChallenge> DailyGameChallenges => Set<DailyGameChallenge>();
    public DbSet<DailyGameAttempt> DailyGameAttempts => Set<DailyGameAttempt>();
    public DbSet<UserRefreshToken> UserRefreshTokens => Set<UserRefreshToken>();
    public DbSet<League> Leagues => Set<League>();
    public DbSet<LeagueGame> LeagueGames => Set<LeagueGame>();
    public DbSet<LeagueMember> LeagueMembers => Set<LeagueMember>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<DuelRoom> DuelRooms => Set<DuelRoom>();
    public DbSet<DuelCommandReceipt> DuelCommandReceipts => Set<DuelCommandReceipt>();
    public DbSet<DuelMatchResult> DuelMatchResults => Set<DuelMatchResult>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<DuelRoom>(e => {
            e.HasKey(x=>x.Id); e.Property(x=>x.Id).ValueGeneratedNever();
            e.Property(x=>x.StateJson).HasColumnType("jsonb");
            e.Property(x=>x.InviteHash).HasMaxLength(64); e.Property(x=>x.InstanceId).HasMaxLength(40);
            e.HasIndex(x=>x.NextActionAtUtc); e.HasIndex(x=>x.HostId);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x=>x.HostId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x=>x.OpponentId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DuelCommandReceipt>(e => {
            e.HasKey(x=>new{x.RoomId,x.ActorId,x.CommandId});
            e.Property(x=>x.ResponseJson).HasColumnType("jsonb"); e.Property(x=>x.Fingerprint).HasMaxLength(64);
            e.HasOne<DuelRoom>().WithMany().HasForeignKey(x=>x.RoomId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DuelMatchResult>(e => {
            e.HasKey(x=>x.Id); e.Property(x=>x.Id).ValueGeneratedNever();
            e.Property(x=>x.Outcome).HasMaxLength(30); e.Property(x=>x.Difficulty).HasMaxLength(20);
            e.HasIndex(x=>new{x.HostId,x.FinishedAtUtc}); e.HasIndex(x=>new{x.OpponentId,x.FinishedAtUtc});
            e.HasOne<DuelRoom>().WithMany().HasForeignKey(x=>x.RoomId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PlayerGuessEvent>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Game).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => new { x.OccurredAtUtc, x.PlayerId });
            entity.HasOne<Player>().WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<League>(entity =>
        {
            entity.HasKey(x=>x.Id);
            entity.Property(x=>x.Id).ValueGeneratedNever();
            entity.Property(x=>x.Name).HasMaxLength(60).IsRequired();
            entity.Property(x=>x.NormalizedName).HasComputedColumnSql("upper(btrim(\"Name\"))", stored: true).IsRequired();
            entity.HasIndex(x=>x.NormalizedName).IsUnique();
            entity.Property(x=>x.AccessCodeHash).HasMaxLength(512).IsRequired();
            entity.HasIndex(x=>new {x.OwnerId,x.CreatedAtUtc});
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x=>x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x=>x.Games).WithOne().HasForeignKey(x=>x.LeagueId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<LeagueGame>(entity =>
        {
            entity.HasKey(x=>new{x.LeagueId,x.Game});
            entity.Property(x=>x.Game).HasMaxLength(40).IsRequired();
        });
        modelBuilder.Entity<LeagueMember>(entity =>
        {
            entity.HasKey(x=>new{x.LeagueId,x.UserId});
            entity.HasIndex(x=>new{x.UserId,x.LeagueId});
            entity.HasOne<League>().WithMany().HasForeignKey(x=>x.LeagueId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x=>x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(x => x.DisplayName).HasMaxLength(101).IsRequired();
            entity.Property(x => x.FirstName).HasMaxLength(50);
            entity.Property(x => x.LastName).HasMaxLength(50);
            entity.Property(x => x.Nickname).HasMaxLength(20);
            entity.Property(x => x.NormalizedNickname).HasMaxLength(20);
            entity.HasIndex(x => x.NormalizedNickname).IsUnique();
            entity.Property(x => x.SubscriptionPlan).HasMaxLength(30).IsRequired();
            entity.HasIndex(x => x.DisplayName);
            entity.HasIndex(x => new { x.IsDeleted, x.CreatedAtUtc });
        });
        modelBuilder.Entity<UserRefreshToken>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ReplacedByTokenHash).HasMaxLength(64);
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.ExpiresAtUtc });
            entity.HasOne(x => x.User).WithMany(x => x.RefreshTokens).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DailyGameChallenge>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Game).HasMaxLength(40).IsRequired();
            entity.Property(x => x.DefinitionJson).HasColumnType("jsonb").IsRequired();
            entity.HasIndex(x => new { x.Game, x.Date }).IsUnique();
        });
        modelBuilder.Entity<DailyGameAttempt>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Game).HasMaxLength(40).IsRequired();
            entity.Property(x => x.StateJson).HasColumnType("jsonb").IsRequired();
            entity.HasIndex(x => new { x.GuestId, x.Game, x.Date }).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.Game, x.Date }).IsUnique().HasFilter("\"UserId\" IS NOT NULL");
            entity.HasIndex(x => new { x.Game, x.Date, x.UserId }).HasFilter("\"LeaderboardEligible\" AND \"UserId\" IS NOT NULL");
            entity.HasOne(x => x.Challenge).WithMany().HasForeignKey(x => x.ChallengeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<GridScoringSchedule>(entity =>
        {
            entity.ToTable(table => table.HasCheckConstraint("CK_GridScoringSchedules_Singleton", "\"Id\" = 1"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
        });
        modelBuilder.Entity<DailyGridChallenge>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.Date, x.Difficulty, x.Ranked }).IsUnique();
            entity.Property(x => x.Difficulty).HasMaxLength(20).IsRequired();
            entity.Property(x => x.DefinitionJson).HasColumnType("jsonb").IsRequired();
        });
        modelBuilder.Entity<DailyGridAttempt>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.GuestId, x.Date, x.ChallengeId }).IsUnique().HasFilter("NOT \"Ranked\"");
            entity.HasIndex(x => new { x.UserId, x.Date, x.ChallengeId }).IsUnique().HasFilter("\"Ranked\" AND \"UserId\" IS NOT NULL");
            entity.HasIndex(x => new { x.Date, x.UserId }).HasFilter("\"LeaderboardEligible\" AND \"UserId\" IS NOT NULL");
            entity.Property(x => x.StateJson).HasColumnType("jsonb").IsRequired();
            entity.HasOne(x => x.Challenge).WithMany().HasForeignKey(x => x.ChallengeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<PlayerSeasonStatistics>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PlayerExternalId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.PlayerName).HasMaxLength(200).IsRequired();
            entity.HasIndex(x => new { x.SeasonStartYear, x.PlayerExternalId }).IsUnique();
        });
        modelBuilder.Entity<Player>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.ExternalId).IsUnique();
            entity.Property(x => x.ExternalId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Nationality).HasMaxLength(100);
            entity.Property(x => x.ProviderExternalId).HasMaxLength(100);
            entity.Property(x => x.NationalityCode).HasMaxLength(10);
            entity.Property(x => x.ImageUrl).HasMaxLength(500);
            entity.HasIndex(x => x.ProviderExternalId);
        });

        modelBuilder.Entity<Team>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.ExternalId).IsUnique();
            entity.Property(x => x.ExternalId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ShortName).HasMaxLength(100);
            entity.Property(x => x.TvCode).HasMaxLength(20);
            entity.Property(x => x.PermanentName).HasMaxLength(200);
            entity.Property(x => x.PermanentAlias).HasMaxLength(100);
            entity.Property(x => x.Country).HasMaxLength(100);
            entity.Property(x => x.CountryCode).HasMaxLength(10);
            entity.Property(x => x.ImageUrl).HasMaxLength(500);
        });

        modelBuilder.Entity<Season>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.ExternalId).IsUnique();
            entity.Property(x => x.ExternalId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(50).IsRequired();
            entity.Property(x => x.CompetitionCode).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Alias).HasMaxLength(20);
        });

        modelBuilder.Entity<PlayerTeamSeason>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.PlayerId, x.TeamId, x.SeasonId }).IsUnique();
            // Game queries start from a club and then find its players. The unique
            // player-first index above cannot efficiently seek by TeamId.
            entity.HasIndex(x => new { x.TeamId, x.PlayerId, x.SeasonId });
            entity.Property(x => x.Source).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ProviderExternalId).HasMaxLength(100);
            entity.Property(x => x.JerseyNumber).HasMaxLength(20);
            entity.Property(x => x.PositionName).HasMaxLength(50);
            entity.HasIndex(x => x.ProviderExternalId);
            entity.HasOne(x => x.Player).WithMany(x => x.TeamSeasons).HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Team).WithMany(x => x.PlayerSeasons).HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Season).WithMany(x => x.PlayerSeasons).HasForeignKey(x => x.SeasonId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DataSyncRun>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Provider).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
            entity.Property(x => x.ErrorMessage).HasMaxLength(4000);
        });
        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ActorType).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Action).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Result).HasMaxLength(20).IsRequired();
            entity.Property(x => x.EntityType).HasMaxLength(50);
            entity.Property(x => x.EntityId).HasMaxLength(100);
            entity.Property(x => x.CorrelationId).HasMaxLength(100);
            entity.Property(x => x.DetailsJson).HasColumnType("jsonb");
            entity.HasIndex(x => x.OccurredAtUtc);
            entity.HasIndex(x => new { x.ActorUserId, x.OccurredAtUtc });
            entity.HasIndex(x => new { x.Action, x.OccurredAtUtc });
            entity.HasIndex(x => new { x.EntityType, x.EntityId, x.OccurredAtUtc });
            entity.HasIndex(x => new { x.Result, x.OccurredAtUtc });
        });
    }
}
