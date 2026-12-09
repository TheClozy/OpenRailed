using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenRailed.GameAdapter;

public sealed record ReleaseUpdate(string Tag, string Name, Uri Notes, Uri? Download, bool Preview);
public sealed record ReleaseUpdateResult(ReleaseUpdate? Release, bool Newer, string Message);

public sealed class ReleaseUpdateClient(HttpClient client)
{
    public static readonly Uri ReleasesPage = new("https://github.com/TheClozy/OpenRailed/releases");
    private const int MaximumResponse = 1048576;

    public async Task<ReleaseUpdateResult> Check(string installedVersion, bool previews, CancellationToken cancellation = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/TheClozy/OpenRailed/releases?per_page=30");
        request.Headers.UserAgent.ParseAdd("OpenRailed/" + installedVersion);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound) return new(null, false, "Releases are not publicly accessible. Open GitHub to sign in or try again after the repository becomes public.");
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) return new(null, false, "GitHub is limiting update requests. Try again later or open Releases.");
            if (!response.IsSuccessStatusCode) return new(null, false, "GitHub is temporarily unavailable. Try again later.");
            if (response.Content.Headers.ContentLength > MaximumResponse) throw new InvalidDataException("Update information is too large.");
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var data = new MemoryStream();
            var buffer = new byte[16384];
            int count;
            while ((count = await input.ReadAsync(buffer, timeout.Token)) > 0)
            {
                if (data.Length + count > MaximumResponse) throw new InvalidDataException("Update information is too large.");
                data.Write(buffer, 0, count);
            }
            using var document = JsonDocument.Parse(data.ToArray());
            if (document.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid release information.");
            ReleaseUpdate? best = null;
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || Flag(item, "draft")) continue;
                var tag = Text(item, "tag_name");
                var preview = Flag(item, "prerelease") || Parse(tag)?.Preview.Length > 0;
                if ((!previews && preview) || Parse(tag) is null || !TrustedLink(Text(item, "html_url"), false, out var notes)) continue;
                Uri? download = null;
                if (item.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                    foreach (var asset in assets.EnumerateArray())
                    {
                        var name = Text(asset, "name");
                        if (name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) && name.Contains("arm64", StringComparison.OrdinalIgnoreCase)
                            && TrustedLink(Text(asset, "browser_download_url"), true, out var uri)) { download = uri; break; }
                    }
                if (best is null || Compare(tag, best.Tag) > 0) best = new(tag, Text(item, "name") is { Length: > 0 } title ? title : tag, notes!, download, preview);
            }
            if (best is null) return new(null, false, "No compatible published releases found.");
            var newer = Compare(best.Tag, installedVersion) > 0;
            return new(best, newer, newer ? "Update available: " + best.Tag : "You are up to date. Latest release: " + best.Tag);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { return new(null, false, "The update check timed out. Try again later."); }
        catch (HttpRequestException) { return new(null, false, "Unable to reach GitHub. Check your connection and retry."); }
        catch (Exception error) when (error is InvalidDataException or JsonException or IOException) { return new(null, false, "GitHub returned invalid update information. Open Releases to check manually."); }
    }

    private static bool TrustedLink(string text, bool download, out Uri? uri)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out uri) || uri.Scheme != "https" || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.Query.Length != 0) return false;
        return uri.AbsolutePath.StartsWith("/TheClozy/OpenRailed/releases/" + (download ? "download/" : "tag/"), StringComparison.OrdinalIgnoreCase);
    }

    private static string Text(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    private static bool Flag(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    private sealed record ReleaseVersion(Version Core, string Preview);
    private static ReleaseVersion? Parse(string value)
    {
        if (value.Length > 128) return null;
        var match = Regex.Match(value, @"^[vV]?(\d+)\.(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (!match.Success) return null;
        var numbers = new int[4];
        for (var index = 0; index < 4; index++) if (match.Groups[index + 1].Success && !int.TryParse(match.Groups[index + 1].Value, out numbers[index])) return null;
        return new(new Version(numbers[0], numbers[1], numbers[2], numbers[3]), match.Groups[5].Value);
    }

    public static int Compare(string first, string second)
    {
        var left = Parse(first) ?? throw new ArgumentException("Invalid release version.", nameof(first));
        var right = Parse(second) ?? throw new ArgumentException("Invalid installed version.", nameof(second));
        var core = left.Core.CompareTo(right.Core);
        if (core != 0) return core;
        if (left.Preview.Length == 0 || right.Preview.Length == 0) return left.Preview.Length == right.Preview.Length ? 0 : left.Preview.Length == 0 ? 1 : -1;
        var a = left.Preview.Split('.');
        var b = right.Preview.Split('.');
        for (var index = 0; index < Math.Min(a.Length, b.Length); index++)
        {
            var numberA = ulong.TryParse(a[index], out var av);
            var numberB = ulong.TryParse(b[index], out var bv);
            var comparison = numberA && numberB ? av.CompareTo(bv) : numberA != numberB ? numberA ? -1 : 1 : string.Compare(a[index], b[index], StringComparison.Ordinal);
            if (comparison != 0) return comparison;
        }
        return a.Length.CompareTo(b.Length);
    }
}
