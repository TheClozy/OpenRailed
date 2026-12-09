using System.Text;
using System.Text.Json;

namespace OpenRailed.GameAdapter;

public sealed record OnlineRelayDiscoveryResult(string? Endpoint, string Message, bool Ready);

public sealed record OnlineRelayProbeResult(bool Reachable, string Message);

public static class OnlineRelayDirectory
{
    public static readonly Uri DirectoryUrl = new("https://raw.githubusercontent.com/TheClozy/OpenRailed/main/relay-servers.json");
    private const int MaximumDirectoryBytes = 65536;
    private const int MaximumHealthBytes = 8192;

    public static bool IsPublicAutoEndpoint(string? value)
    {
        if (value is not { Length: > 0 } || !OnlineEndpointPolicy.IsValid(value)) return false;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase);
    }

    public static string? ParseFirstValidEndpoint(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("default", out var defaultElement) && defaultElement.ValueKind == JsonValueKind.String)
            {
                var candidate = defaultElement.GetString()?.Trim();
                if (IsPublicAutoEndpoint(candidate)) return candidate;
            }
            if (root.TryGetProperty("servers", out var serversElement) && serversElement.ValueKind == JsonValueKind.Array)
                return FindInArray(serversElement);
        }
        else if (root.ValueKind == JsonValueKind.Array)
        {
            return FindInArray(root);
        }
        return null;
    }

    private static string? FindInArray(JsonElement array)
    {
        foreach (var item in array.EnumerateArray())
        {
            string? candidate = item.ValueKind switch
            {
                JsonValueKind.String => item.GetString()?.Trim(),
                JsonValueKind.Object when item.TryGetProperty("url", out var urlElement) && urlElement.ValueKind == JsonValueKind.String => urlElement.GetString()?.Trim(),
                _ => null
            };
            if (IsPublicAutoEndpoint(candidate)) return candidate;
        }
        return null;
    }

    public static Uri? HealthUri(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return null;
        var trimmed = endpoint.Trim();
        if (!OnlineEndpointPolicy.IsValid(trimmed) || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return null;
        var builder = new UriBuilder(uri)
        {
            Scheme = uri.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase) ? "https" : "http",
            Path = "/health",
            Query = "",
            Fragment = ""
        };
        return builder.Uri;
    }

    public static async Task<OnlineRelayDiscoveryResult> DiscoverAsync(HttpClient client, string? cachedEndpoint = null, CancellationToken cancellation = default, Uri? directoryUri = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, directoryUri ?? DirectoryUrl);
            request.Headers.UserAgent.ParseAdd("OpenRailed/1.0");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException($"HTTP {(int)response.StatusCode}");
            var body = await ReadTextAsync(response.Content, MaximumDirectoryBytes, timeout.Token);
            var endpoint = ParseFirstValidEndpoint(body);
            if (endpoint is not null) return new(endpoint, "Automatic online server ready.", true);
            return new(null, "No automatic public server is published yet. Use Custom server or add a relay URL to relay-servers.json.", false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException or IOException)
        {
            if (IsPublicAutoEndpoint(cachedEndpoint))
                return new(cachedEndpoint!.Trim(), "Using cached automatic online server.", true);
            return new(null, "Unable to reach the online server directory. Check your connection or use Custom server.", false);
        }
    }

    public static async Task<OnlineRelayProbeResult> WarmUpAndProbeAsync(HttpClient client, string? endpoint, CancellationToken cancellation = default)
    {
        var healthUri = HealthUri(endpoint);
        if (healthUri is null) return new(false, "Invalid online server address.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, healthUri);
            request.Headers.UserAgent.ParseAdd("OpenRailed/1.0");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
                return new(false, $"Server responded with HTTP {(int)response.StatusCode}.");
            var body = await ReadTextAsync(response.Content, MaximumHealthBytes, timeout.Token);
            if (body.Contains("OpenRailed Relay", StringComparison.OrdinalIgnoreCase))
                return new(true, "Online server is awake and ready.");
            return new(false, "Endpoint did not identify as an OpenRailed Relay.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new(false, "Server is waking up. Try again in a few seconds.");
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            return new(false, "Unable to reach the online server.");
        }
    }

    private static async Task<string> ReadTextAsync(HttpContent content, int maximumBytes, CancellationToken cancellation)
    {
        if (content.Headers.ContentLength > maximumBytes) throw new InvalidDataException("Response exceeds size limit.");
        await using var input = await content.ReadAsStreamAsync(cancellation);
        using var data = new MemoryStream();
        var buffer = new byte[4096];
        int count;
        while ((count = await input.ReadAsync(buffer, cancellation)) > 0)
        {
            if (data.Length + count > maximumBytes) throw new InvalidDataException("Response exceeds size limit.");
            data.Write(buffer, 0, count);
        }
        return Encoding.UTF8.GetString(data.GetBuffer(), 0, (int)data.Length);
    }
}
