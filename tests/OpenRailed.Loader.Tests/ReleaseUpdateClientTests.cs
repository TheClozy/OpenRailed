using System.Net;
using System.Text;
using OpenRailed.GameAdapter;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class ReleaseUpdateClientTests
{
    private sealed class Handler(HttpStatusCode code, string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("api.github.com", request.RequestUri!.Host);
            Assert.Null(request.Headers.Authorization);
            Assert.NotEmpty(request.Headers.UserAgent);
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    [Theory]
    [InlineData("v0.2", "0.1", 1)]
    [InlineData("v0.1.0", "0.1", 0)]
    [InlineData("0.2-beta.10", "0.2-beta.2", 1)]
    [InlineData("0.2", "0.2-rc.1", 1)]
    [InlineData("0.2-beta", "0.2", -1)]
    [InlineData("0.1+build.30", "0.1+build.20", 0)]
    public void VersionsRespectReleaseAndPreviewOrdering(string first, string second, int expected)
        => Assert.Equal(expected, Math.Sign(ReleaseUpdateClient.Compare(first, second)));

    [Fact]
    public async Task PrivateRepositoryDoesNotReportCurrentVersionAsUpToDate()
    {
        using var http = new HttpClient(new Handler(HttpStatusCode.NotFound, "{}"));
        var result = await new ReleaseUpdateClient(http).Check("0.1", true);
        Assert.Null(result.Release);
        Assert.Contains("not publicly accessible", result.Message);
    }

    [Fact]
    public async Task HighestAllowedReleaseWinsAndOnlyOfficialArm64AssetIsOffered()
    {
        var json = """
        [
          {"tag_name":"v0.3-beta.1","prerelease":true,"html_url":"https://github.com/TheClozy/OpenRailed/releases/tag/v0.3-beta.1"},
          {"tag_name":"v9.0","draft":true,"html_url":"https://github.com/TheClozy/OpenRailed/releases/tag/v9.0"},
          {"tag_name":"v0.2","html_url":"https://github.com/TheClozy/OpenRailed/releases/tag/v0.2","assets":[
            {"name":"android-arm64.apk","browser_download_url":"https://evil.example/unsafe.apk"},
            {"name":"android-arm64.apk","browser_download_url":"https://github.com/TheClozy/OpenRailed/releases/download/v0.2/android-arm64.apk"} ]},
          {"tag_name":"v0.1","html_url":"https://github.com/TheClozy/OpenRailed/releases/tag/v0.1"}
        ]
        """;
        using var http = new HttpClient(new Handler(HttpStatusCode.OK, json));
        var stable = await new ReleaseUpdateClient(http).Check("0.1", false);
        Assert.True(stable.Newer);
        Assert.Equal("v0.2", stable.Release!.Tag);
        Assert.Equal("github.com", stable.Release.Download!.Host);
        var preview = await new ReleaseUpdateClient(http).Check("0.1", true);
        Assert.Equal("v0.3-beta.1", preview.Release!.Tag);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    public async Task InvalidPayloadsAreHandled(string json)
    {
        using var http = new HttpClient(new Handler(HttpStatusCode.OK, json));
        Assert.Null((await new ReleaseUpdateClient(http).Check("0.1", true)).Release);
    }

    [Fact]
    public async Task OversizedPayloadIsRejected()
    {
        using var http = new HttpClient(new Handler(HttpStatusCode.OK, new string('x', 1048577)));
        Assert.Null((await new ReleaseUpdateClient(http).Check("0.1", true)).Release);
    }
}
