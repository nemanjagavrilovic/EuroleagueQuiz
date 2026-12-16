using System.Globalization;
using System.Text;
using EuroleagueQuiz.Domain.Entities;
namespace EuroleagueQuiz.Application.Services;

// A few thousand names fit comfortably in memory. Read-only entries are built
// once per cache lifetime, instead of running a remote wildcard query per key.
public sealed class PlayerNameSearchIndex
{
    private readonly Entry[] entries;
    public PlayerNameSearchIndex(IEnumerable<Player> players) => entries = players
        .OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id)
        .Select(p => new Entry(p, Normalize($"{p.FirstName} {p.LastName} {p.DisplayName}"))).ToArray();
    public IReadOnlyList<Player> Search(string term, int limit)
    {
        var words = Normalize(term).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0 || limit <= 0) return [];
        return entries.Where(entry => words.All(word => entry.Name.Contains(word, StringComparison.Ordinal)))
            .Take(Math.Min(limit, 50)).Select(entry => entry.Player).ToArray();
    }
    private static string Normalize(string value)
    {
        var result = new StringBuilder();
        foreach (var character in value.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            result.Append(character switch { 'đ' => "dj", 'ł' => "l", 'ø' => "o", _ => character.ToString() });
        }
        return result.ToString().Normalize(NormalizationForm.FormC);
    }
    private sealed record Entry(Player Player, string Name);
}
