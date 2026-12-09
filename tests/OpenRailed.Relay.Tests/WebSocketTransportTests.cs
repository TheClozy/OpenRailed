using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenRailed.Runtime.Compatibility;
using Xunit;

namespace OpenRailed.Relay.Tests;

public sealed class WebSocketTransportTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidWelcomeAndRosterExposeUsefulErrors(bool roster)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.UseWebSockets();
        app.Map("/session", async context =>
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var welcome = new CloudPacket("Welcome", Version: roster ? CloudProtocol.Version : "wrong-version");
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(welcome), WebSocketMessageType.Text, true, context.RequestAborted);
            if (roster)
            {
                CloudPacket request;
                do
                {
                    var buffer = new byte[16384];
                    var received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), context.RequestAborted);
                    request = JsonSerializer.Deserialize<CloudPacket>(buffer.AsSpan(0, received.Count))!;
                } while (request.Kind != "Host");
                await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new CloudPacket("Joined", Request: request.Request, Id: "test1", Peer: 1, Room: [], Peers: [new LanPeer(-1, "Bad", 1, [])])), WebSocketMessageType.Text, true, context.RequestAborted);
            }
            try { while (true) await socket.ReceiveAsync(new ArraySegment<byte>(new byte[16384]), context.RequestAborted); }
            catch (Exception error) when (error is WebSocketException or OperationCanceledException) { }
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single().Replace("http://", "ws://") + "/session";
        using var transport = new WebSocketTransport("Player", address, TimeSpan.FromMilliseconds(10));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        if (roster)
        {
            while (!transport.Connected) await Task.Delay(10, timeout.Token);
            transport.Host("test1", []);
        }
        while (transport.LastError.Length == 0) await Task.Delay(10, timeout.Token);
        Assert.Contains(roster ? "roster" : "Incompatible", transport.LastError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ColdServerRetriesAutomaticallyWithoutFalseDisconnectEvent()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.UseWebSockets();
        var attempts = 0;
        var hub = new OpenRailed.Relay.RelayHub();
        app.Map("/session", async context =>
        {
            if (Interlocked.Increment(ref attempts) == 1) { context.Response.StatusCode = 503; return; }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await hub.Serve(socket, context.RequestAborted);
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single().Replace("http://", "ws://") + "/session";
        using var transport = new WebSocketTransport("Player", address, TimeSpan.FromMilliseconds(10));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!transport.Connected) await Task.Delay(10, timeout.Token);
        Assert.Equal(2, attempts);
        Assert.Empty(transport.LastError);
        while (transport.TryRead(out var item)) Assert.NotEqual("Disconnected", item.Kind);
    }
    [Theory]
    [InlineData(503, "capacity", "full")]
    [InlineData(429, "address-limit", "connection limit")]
    public async Task ExplicitCapacityRejectionsDoNotPretendServerIsWaking(int status, string rejection, string message)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.UseWebSockets();
        var attempts = 0;
        app.Map("/session", context =>
        {
            Interlocked.Increment(ref attempts);
            context.Response.StatusCode = status;
            context.Response.Headers["X-OpenRailed-Rejection"] = rejection;
            return Task.CompletedTask;
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single().Replace("http://", "ws://") + "/session";
        using var transport = new WebSocketTransport("Player", address, TimeSpan.FromMilliseconds(10));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (transport.LastError.Length == 0) await Task.Delay(10, timeout.Token);
        await Task.Delay(150, timeout.Token);
        Assert.Contains(message, transport.LastError, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("waking", transport.LastError);
        Assert.Equal(1, attempts);
    }

}
