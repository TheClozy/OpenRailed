using OpenRailed.GameAdapter;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class OnlineEndpointPolicyTests
{
    [Theory]
    [InlineData("wss://relay.example/session", true)]
    [InlineData("ws://127.0.0.1:27842/session", true)]
    [InlineData("ws://localhost:27842/session", true)]
    [InlineData("ws://relay.example/session", false)]
    [InlineData("https://relay.example/session", false)]
    [InlineData("wss://user:password@relay.example/session", false)]
    [InlineData("wss://relay.example/session#fragment", false)]
    [InlineData("", false)]
    [InlineData("ws://[::1]:27842/session", true)]
    [InlineData("WSS://relay.example/session", true)]
    [InlineData("WS://LOCALHOST/session", true)]
    [InlineData("ws://[2001:db8::1]/session", false)]
    [InlineData("wss://user@relay.example/session", false)]
    [InlineData("wss://relay.example/session\n", false)]
    public void ServerValidationDoesNotRequireTheExternalGameRuntime(string value, bool expected)
    {
        Assert.Equal(expected, OnlineEndpointPolicy.IsValid(value));
        Assert.DoesNotContain(AppDomain.CurrentDomain.GetAssemblies(), assembly => assembly.GetName().Name == "UnrailedPC");
    }
}
