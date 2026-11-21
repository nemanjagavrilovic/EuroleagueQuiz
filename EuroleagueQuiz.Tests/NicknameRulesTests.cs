using EuroleagueQuiz.Infrastructure.Identity;
using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EuroleagueQuiz.Tests;

public sealed class NicknameRulesTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("   ", true)]
    [InlineData("Roll_7", true)]
    [InlineData("Đukić_7", true)]
    [InlineData("Πανα_13", true)]
    [InlineData("ab", false)]
    [InlineData("name with space", false)]
    [InlineData("<script>", false)]
    [InlineData("name@example.test", false)]
    [InlineData("abcdefghijklmnopqrstu", false)]
    public void Validates_optional_nickname_format(string? value, bool valid) => Assert.Equal(valid, NicknameRules.IsValid(value));

    [Fact]
    public void Normalization_prevents_case_and_compatibility_variants_from_claiming_another_nickname()
    {
        Assert.Equal(NicknameRules.Normalize(" Courtside_7 "), NicknameRules.Normalize("COURTSIDE_7"));
        Assert.Equal(NicknameRules.Normalize("Player"), NicknameRules.Normalize("Ｐｌａｙｅｒ"));
        Assert.Equal(NicknameRules.Normalize("Jović"), NicknameRules.Normalize("Jovic\u0301"));
    }

    [Fact]
    public async Task Identity_validator_rejects_a_duplicate_and_checks_the_current_user_id()
    {
        var repository = new Nicknames { Taken = true };
        var user = new ApplicationUser { Id = Guid.NewGuid(), Nickname = " CourtSide_7 " };
        var result = await new NicknameUserValidator(repository).ValidateAsync(null!, user);
        Assert.False(result.Succeeded);
        Assert.Equal("DuplicateNickname", Assert.Single(result.Errors).Code);
        Assert.Equal(("COURTSIDE_7", user.Id), repository.Lookup);
    }

    [Fact]
    public async Task Identity_validator_accepts_an_available_nickname_and_preserves_full_name_fallback()
    {
        var repository = new Nicknames();
        var validator = new NicknameUserValidator(repository);
        var user = new ApplicationUser { Id = Guid.NewGuid(), FirstName = "Jane", LastName = "Doe", Nickname = " CourtSide_7 " };
        Assert.True((await validator.ValidateAsync(null!, user)).Succeeded);
        Assert.Equal("CourtSide_7", user.DisplayName);
        user.Nickname = " ";
        Assert.True((await validator.ValidateAsync(null!, user)).Succeeded);
        Assert.Null(user.Nickname);
        Assert.Null(user.NormalizedNickname);
        Assert.Equal("Jane Doe", user.DisplayName);
    }

    [Fact]
    public void Database_model_enforces_unique_non_required_nicknames()
    {
        using var db = new EuroleagueDbContext(new DbContextOptionsBuilder<EuroleagueDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=not_used;Username=not_used").Options);
        var entity = db.Model.FindEntityType(typeof(ApplicationUser))!;
        Assert.True(entity.FindProperty(nameof(ApplicationUser.Nickname))!.IsNullable);
        Assert.True(entity.FindProperty(nameof(ApplicationUser.NormalizedNickname))!.IsNullable);
        Assert.True(entity.GetIndexes().Single(index => index.Properties.Select(x => x.Name)
            .SequenceEqual([nameof(ApplicationUser.NormalizedNickname)])).IsUnique);
        Assert.Contains(NicknameRules.UniqueIndexName, db.Database.GenerateCreateScript());
    }

    [Fact]
    public void Only_the_nickname_constraint_is_handled_as_a_racing_nickname_claim()
    {
        var duplicate = new PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: NicknameRules.UniqueIndexName);
        Assert.True(NicknameRules.IsUniqueConflict(new DbUpdateException("conflict", duplicate)));
        var other = new PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "UserNameIndex");
        Assert.False(NicknameRules.IsUniqueConflict(new DbUpdateException("conflict", other)));
    }

    private sealed class Nicknames : IUserNicknameRepository
    {
        public bool Taken { get; init; }
        public (string, Guid)? Lookup { get; private set; }
        public Task<bool> IsTakenAsync(string normalizedNickname, Guid excludingUserId)
        { Lookup = (normalizedNickname, excludingUserId); return Task.FromResult(Taken); }
    }
}
