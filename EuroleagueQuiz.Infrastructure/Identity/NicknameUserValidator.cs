using EuroleagueQuiz.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EuroleagueQuiz.Infrastructure.Identity;

public interface IUserNicknameRepository
{
    Task<bool> IsTakenAsync(string normalizedNickname, Guid excludingUserId);
}

public sealed class UserNicknameRepository(EuroleagueDbContext db) : IUserNicknameRepository
{
    // Deleted accounts retain their nickname to avoid impersonating their history.
    public Task<bool> IsTakenAsync(string normalizedNickname, Guid excludingUserId) => db.Users.AsNoTracking()
        .AnyAsync(user => user.Id != excludingUserId && user.NormalizedNickname == normalizedNickname);
}

public sealed class NicknameUserValidator(IUserNicknameRepository nicknames) : IUserValidator<ApplicationUser>
{
    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        if (!NicknameRules.IsValid(user.Nickname))
            return IdentityResult.Failed(new IdentityError { Code = "InvalidNickname", Description = NicknameRules.InvalidMessage });
        var normalized = NicknameRules.Normalize(user.Nickname);
        if (normalized is not null && await nicknames.IsTakenAsync(normalized, user.Id))
            return IdentityResult.Failed(new IdentityError { Code = "DuplicateNickname", Description = NicknameRules.TakenMessage });
        NicknameRules.Apply(user, user.Nickname);
        return IdentityResult.Success;
    }
}
