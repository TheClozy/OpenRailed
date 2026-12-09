using System;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Net;

namespace OpenRailed.Networking;

public static class NetworkPolicy
{
    public static bool ValidEndpoint(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2048 || value.Any(char.IsControl)
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Host.Length == 0
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment)) return false;
        var host = uri.IdnHost.Trim('[', ']');
        return uri.Scheme == "wss" || (uri.Scheme == "ws" && (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address))));
    }

    public static string CleanName(string value)
    {
        var builder = new StringBuilder();
        foreach (var rune in (value ?? "").Trim().EnumerateRunes())
        {
            if (Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format || rune.Value is '{' or '}' or 0xFFFD) continue;
            if (builder.Length + rune.Utf16SequenceLength > 24) break;
            builder.Append(rune.ToString());
        }
        var clean = builder.ToString().Trim();
        return clean.Length == 0 ? "Player" : clean;
    }
}
