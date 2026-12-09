using System.Globalization;
using System.Text;

namespace OpenRailed.Core.Input;

public static class PlayerIdentity
{
    public static string Normalize(string? value)
    {
        var result = new StringBuilder();
        foreach (var rune in (value ?? "").Trim().EnumerateRunes())
        {
            if (Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format || rune.Value is '{' or '}' or 0xFFFD) continue;
            if (result.Length + rune.Utf16SequenceLength > 24) break;
            result.Append(rune.ToString());
        }
        var name = result.ToString().Trim();
        return name.Length == 0 ? "Player" : name;
    }
}
