using System.Net;
using System.Text;
using OpenRailed.GameAdapter;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class OnlineRelayDirectoryTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }

    [Theory]
    [InlineData("{\"schema\":1,\"default\":\"wss://relay.example.com/session\",\"servers\":[]}", "wss://relay.example.com/session")]
    [InlineData("{\"default\":\"\",\"servers\":[\"wss://one.example.com/session\",\"wss://two.example.com/session\"]}", "wss://one.example.com/session")]
    [InlineData("{\"default\":\"\",\"servers\":[{\"url\":\"wss://obj.example.com/session\"}]}", "wss://obj.example.com/session")]
    [InlineData("{\"default\":\"ws://localhost:27842/session\",\"servers\":[]}", null)]
    [InlineData("{\"default\":\"http://insecure.example.com/session\",\"servers\":[]}", null)]
    [InlineData("{\"schema\":1,\"default\":\"\",\"servers\":[]}", null)]
    public void ParseFirstValidEndpointValidatesPublicWssUrls(string json, string? expected)
    {
        Assert.Equal(expected, OnlineRelayDirectory.ParseFirstValidEndpoint(json));
    }

    [Theory]
    [InlineData("wss://openrailed-relay.onrender.com/session", "https://openrailed-relay.onrender.com/health")]
    [InlineData("ws://localhost:27842/session", "http://localhost:27842/health")]
    [InlineData("not a url", null)]
    public void HealthUriConvertsRelayEndpointToHealthCheckUrl(string endpoint, string? expected)
    {
        Assert.Equal(expected, OnlineRelayDirectory.HealthUri(endpoint)?.AbsoluteUri);
    }

    [Fact]
    public async Task DiscoverAsyncReturnsPublishedEndpointOrFallsBackToCache()
    {
        using var liveClient = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"default\":\"wss://live.example.com/session\"}", Encoding.UTF8, "application/json")
        }));
        var live = await OnlineRelayDirectory.DiscoverAsync(liveClient, directoryUri: new Uri("https://example.test/relay.json"));
        Assert.True(live.Ready);
        Assert.Equal("wss://live.example.com/session", live.Endpoint);

        using var emptyClient = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"default\":\"\",\"servers\":[]}", Encoding.UTF8, "application/json")
        }));
        var empty = await OnlineRelayDirectory.DiscoverAsync(emptyClient, "wss://cached.example.com/session", directoryUri: new Uri("https://example.test/relay.json"));
        Assert.False(empty.Ready);
        Assert.Null(empty.Endpoint);

        using var offlineClient = new HttpClient(new StubHandler(_ => throw new HttpRequestException("offline")));
        var cached = await OnlineRelayDirectory.DiscoverAsync(offlineClient, "wss://cached.example.com/session", directoryUri: new Uri("https://example.test/relay.json"));
        Assert.True(cached.Ready);
        Assert.Equal("wss://cached.example.com/session", cached.Endpoint);

        var uncached = await OnlineRelayDirectory.DiscoverAsync(offlineClient, directoryUri: new Uri("https://example.test/relay.json"));
        Assert.False(uncached.Ready);
        Assert.Null(uncached.Endpoint);
    }

    [Fact]
    public async Task WarmUpAndProbeAsyncChecksRelayIdentityAndStatus()
    {
        using var healthyClient = new HttpClient(new StubHandler(request =>
        {
            Assert.Equal("https://relay.example.com/health", request.RequestUri?.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"service\":\"OpenRailed Relay\"}", Encoding.UTF8, "application/json")
            };
        }));
        var healthy = await OnlineRelayDirectory.WarmUpAndProbeAsync(healthyClient, "wss://relay.example.com/session");
        Assert.True(healthy.Reachable);

        using var errorClient = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var unavailable = await OnlineRelayDirectory.WarmUpAndProbeAsync(errorClient, "wss://relay.example.com/session");
        Assert.False(unavailable.Reachable);

        using var wrongServiceClient = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"service\":\"Other\"}", Encoding.UTF8, "application/json")
        }));
        var wrongService = await OnlineRelayDirectory.WarmUpAndProbeAsync(wrongServiceClient, "wss://relay.example.com/session");
        Assert.False(wrongService.Reachable);
    }
}
