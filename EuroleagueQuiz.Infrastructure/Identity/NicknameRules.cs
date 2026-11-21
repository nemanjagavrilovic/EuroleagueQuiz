using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EuroleagueQuiz.Infrastructure.Identity;

public static partial class NicknameRules
{
    public const string UniqueIndexName = "IX_AspNetUsers_NormalizedNickname";
    public const string InvalidMessage = "Use 3–20 letters, numbers or underscores for your nickname, or leave it blank.";
    public const string TakenMessage = "This nickname is already taken. Choose another one.";

    public static string? Canonicalize(string? nickname) => string.IsNullOrWhiteSpace(nickname)
        ? null : nickname.Trim().Normalize(NormalizationForm.FormKC);

    public static string? Normalize(string? nickname) => Canonicalize(nickname)?.ToUpperInvariant();

    public static bool IsValid(string? nickname)
    {
        var value = Canonicalize(nickname);
        return value is null || (value.Length is >= 3 and <= 20 && AllowedCharacters().IsMatch(value));
    }

    public static void Apply(ApplicationUser user, string? nickname)
    {
        user.Nickname = Canonicalize(nickname);
        user.NormalizedNickname = Normalize(user.Nickname);
        var fullName = string.Join(" ", new[] { user.FirstName?.Trim(), user.LastName?.Trim() }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        user.DisplayName = user.Nickname ?? (fullName.Length > 0 ? fullName : user.DisplayName);
    }

    public static bool IsUniqueConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: UniqueIndexName };

    [GeneratedRegex(@"\A[\p{L}\p{N}_]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedCharacters();
}
