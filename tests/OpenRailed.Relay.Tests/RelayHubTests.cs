using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenRailed.Relay;
using OpenRailed.Runtime.Compatibility;
using Xunit;

namespace OpenRailed.Relay.Tests;

public sealed class RelayHubTests
{
    private sealed class Server(RelayLimits? limits = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseContentRoot(AppContext.BaseDirectory);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<RelayHub>();
                services.AddSingleton(new RelayHub(limits));
            });
        }
    }

    private static async Task Send(WebSocket socket, CloudPacket packet)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(packet), WebSocketMessageType.Text, true, timeout.Token);
    }

    private static async Task<CloudPacket> Until(WebSocket socket, string kind)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        while (true)
        {
            using var message = new MemoryStream();
            var buffer = new byte[16384];
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                Assert.NotEqual(WebSocketMessageType.Close, result.MessageType);
                message.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);
            var packet = JsonSerializer.Deserialize<CloudPacket>(message.ToArray())!;
            if (packet.Kind == kind) return packet;
        }
    }

    private static async Task<WebSocket> Connect(Server server, string name)
    {
        var socket = await server.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/session"), CancellationToken.None);
        await Send(socket, new CloudPacket("Hello", Name: name, Version: CloudProtocol.Version));
        await Until(socket, "Welcome");
        return socket;
    }

    [Fact]
    public async Task HostLeaveClosesClientsAndRemovesLobby()
    {
        using var server = new Server();
        using var host = await Connect(server, "Host");
        using var guest = await Connect(server, "Guest");
        await Send(host, new CloudPacket("Host", Id: "room1", Slots: 1, Data: [], Room: []));
        await Until(host, "Joined");
        await Send(guest, new CloudPacket("Join", Id: "room1", Slots: 1, Data: []));
        Assert.Equal(2, (await Until(guest, "Joined")).Peers.Length);
        await Send(host, new CloudPacket("Leave"));
        Assert.Contains("host disconnected", (await Until(guest, "Closed")).Message);
        await Send(guest, new CloudPacket("List"));
        Assert.Empty((await Until(guest, "List")).Lobbies);
    }

    [Fact]
    public async Task SlotsCannotOverflowAndOnlyHostCanKick()
    {
        using var server = new Server();
        using var host = await Connect(server, "{Host}\n");
        using var guest = await Connect(server, "Guest");
        using var third = await Connect(server, "Third");
        await Send(host, new CloudPacket("Host", Id: "room2", Slots: 3, Data: [], Room: []));
        await Until(host, "Joined");
        await Send(guest, new CloudPacket("Join", Id: "room2", Slots: 2, Data: []));
        Assert.Contains("full", (await Until(guest, "Error")).Message);
        await Send(guest, new CloudPacket("Join", Id: "room2", Slots: 1, Data: []));
        var joined = await Until(guest, "Joined");
        Assert.Equal("Host", joined.Peers[0].Name);
        await Send(third, new CloudPacket("Kick", Peer: joined.Peer));
        await Send(host, new CloudPacket("Metadata", Slots: 3, Data: [7]));
        Assert.Equal(2, (await Until(guest, "Roster")).Peers.Length);
        await Send(host, new CloudPacket("Kick", Peer: joined.Peer));
        await Until(guest, "Closed");
    }

    [Fact]
    public async Task DuplicateHelloHasSpecificError()
    {
        using var server = new Server();
        using var socket = await Connect(server, "Player");
        await Send(socket, new CloudPacket("Hello", Version: CloudProtocol.Version));
        Assert.Equal("Hello has already been accepted.", (await Until(socket, "Error")).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidOrOversizedHandshakeClosesOnlyOffendingConnection(bool oversized)
    {
        using var server = new Server();
        using var socket = await server.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/session"), CancellationToken.None);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var bytes = oversized ? new byte[17000] : new byte[] { 123, 33 };
        try { await socket.SendAsync(bytes, WebSocketMessageType.Text, true, timeout.Token); }
        catch (WebSocketException) { }
        await Assert.ThrowsAnyAsync<Exception>(async () => await socket.ReceiveAsync(new ArraySegment<byte>(new byte[1]), timeout.Token));
        using var healthy = await Connect(server, "Healthy");
        await Send(healthy, new CloudPacket("Ping"));
        await Until(healthy, "Pong");
        Assert.Equal(0, server.Services.GetRequiredService<RelayHub>().IncomingBytes);
    }

    [Fact]
    public async Task PerAddressLimitRejectsAdditionalSocketWithoutEvictingExistingPlayer()
    {
        using var server = new Server(new RelayLimits { MaxPerAddress = 1 });
        using var first = await Connect(server, "First");
        var blocked = await Assert.ThrowsAnyAsync<Exception>(() => server.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/session"), CancellationToken.None));
        Assert.Contains("429", blocked.Message);
        await Send(first, new CloudPacket("Ping"));
        await Until(first, "Pong");
    }

    [Fact]
    public async Task GlobalCapacityIsRejectedBeforeWebSocketUpgrade()
    {
        using var server = new Server(new RelayLimits { MaxConnections = 1 });
        using var first = await Connect(server, "First");
        var blocked = await Assert.ThrowsAnyAsync<Exception>(() => server.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/session"), CancellationToken.None));
        Assert.Contains("503", blocked.Message);
        await Send(first, new CloudPacket("Ping"));
        await Until(first, "Pong");
    }

    [Fact]
    public async Task SharedProxySettingsAllowMoreThanEightClients()
    {
        using var server = new Server(new RelayLimits { MaxConnections = 64, MaxPerAddress = 64 });
        var clients = new List<WebSocket>();
        try
        {
            for (var index = 0; index < 9; index++) clients.Add(await Connect(server, "Player" + index));
            await Send(clients[^1], new CloudPacket("Ping"));
            await Until(clients[^1], "Pong");
        }
        finally { foreach (var client in clients) client.Dispose(); }
    }

    [Fact]
    public void FailedUpgradeReservationCanBeReleasedOnlyOnce()
    {
        var hub = new RelayHub(new RelayLimits { MaxConnections = 1 });
        var lease = hub.ReserveConnection("address", out var rejection);
        Assert.NotNull(lease);
        Assert.Empty(rejection);
        Assert.Null(hub.ReserveConnection("another", out var full));
        Assert.Equal("capacity", full);
        lease.Dispose();
        lease.Dispose();
        using var replacement = hub.ReserveConnection("address", out rejection);
        Assert.NotNull(replacement);
        Assert.Empty(rejection);
    }

    [Fact]
    public async Task IdleHandshakeReleasesAddressSlot()
    {
        using var server = new Server(new RelayLimits { MaxPerAddress = 1, HelloTimeoutMilliseconds = 100 });
        using var idle = await server.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/session"), CancellationToken.None);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await Assert.ThrowsAnyAsync<Exception>(async () => await idle.ReceiveAsync(new ArraySegment<byte>(new byte[1]), timeout.Token));
        using var healthy = await Connect(server, "Healthy");
        await Send(healthy, new CloudPacket("Ping"));
        await Until(healthy, "Pong");
    }

    [Fact]
    public async Task BinaryAndJsonClientsInteroperateAndBinaryPeersReceiveBinaryFrames()
    {
        using var server = new Server();
        using var binaryHost = await server.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/session"), CancellationToken.None);
        await Send(binaryHost, new CloudPacket("Hello", Name: "Host", Version: CloudProtocol.Version, Binary: true));
        Assert.True((await Until(binaryHost, "Welcome")).Binary);

        using var binaryPeer = await server.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/session"), CancellationToken.None);
        await Send(binaryPeer, new CloudPacket("Hello", Name: "BinPeer", Version: CloudProtocol.Version, Binary: true));
        Assert.True((await Until(binaryPeer, "Welcome")).Binary);

        using var jsonPeer = await Connect(server, "JsonPeer");

        await Send(binaryHost, new CloudPacket("Host", Id: "binroom", Slots: 1, Data: [], Room: []));
        await Until(binaryHost, "Joined");
        await Send(binaryPeer, new CloudPacket("Join", Id: "binroom", Slots: 1, Data: []));
        await Until(binaryPeer, "Joined");
        await Send(jsonPeer, new CloudPacket("Join", Id: "binroom", Slots: 1, Data: []));
        await Until(jsonPeer, "Joined");

        byte[] binaryPayload = [10, 20, 30, 40];
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
        {
            await binaryHost.SendAsync(CloudBinaryFrame.EncodeData(0, 42, -1, binaryPayload, 0, binaryPayload.Length), WebSocketMessageType.Binary, true, timeout.Token);
        }

        // Binary peer receives a WebSocket Binary frame
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
        {
            while (true)
            {
                using var ms = new MemoryStream();
                var buffer = new byte[1024];
                WebSocketReceiveResult result;
                do
                {
                    result = await binaryPeer.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                    ms.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);
                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    Assert.True(CloudBinaryFrame.TryDecodeData(ms.GetBuffer(), checked((int)ms.Length), out var peer, out var code, out var target, out var data));
                    Assert.Equal(1, peer);
                    Assert.Equal(42, code);
                    Assert.Equal(-1, target);
                    Assert.Equal(binaryPayload, data);
                    break;
                }
            }
        }

        // JSON-only peer receives the same payload as a JSON Data packet
        var fromHost = await Until(jsonPeer, "Data");
        Assert.Equal(1, fromHost.Peer);
        Assert.Equal(42, fromHost.Code);
        Assert.Equal(binaryPayload, fromHost.Data);

        // JSON-only peer sends JSON Data; binary host receives it as Binary frame
        byte[] jsonPayload = [99, 100];
        await Send(jsonPeer, new CloudPacket("Data", Code: 7, Target: 1, Data: jsonPayload));
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
        {
            while (true)
            {
                using var ms = new MemoryStream();
                var buffer = new byte[1024];
                WebSocketReceiveResult result;
                do
                {
                    result = await binaryHost.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                    ms.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);
                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    Assert.True(CloudBinaryFrame.TryDecodeData(ms.GetBuffer(), checked((int)ms.Length), out var peer, out var code, out var target, out var data));
                    Assert.Equal(3, peer);
                    Assert.Equal(7, code);
                    Assert.Equal(1, target);
                    Assert.Equal(jsonPayload, data);
                    break;
                }
            }
        }
    }
}
