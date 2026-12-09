using System.Net;
using System.Net.Sockets;
using OpenRailed.Runtime.Compatibility;
using Xunit;

namespace OpenRailed.Loader.Tests;

[CollectionDefinition("LAN", DisableParallelization = true)]
public sealed class LanCollection { }

[Collection("LAN")]
public sealed class LanTransportTests
{
    private readonly int discoveryPort = FreePort();
    private static int FreePort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }
    private static async Task Wait(Func<bool> condition, int seconds = 8)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        while (!condition()) await Task.Delay(20, timeout.Token);
    }

    private static async Task<LanLobby> Find(LanTransport client)
    {
        client.Refresh();
        try { await Wait(() => client.Lobbies.Length > 0); }
        catch (OperationCanceledException) { throw new Exception(client.LastError); }
        return client.Lobbies[0];
    }

    [Fact]
    public async Task DiscoveryListsHostAndOriginalPayloadCrossesConnection()
    {
        using var host = new LanTransport("Host", discoveryPort);
        using var client = new LanTransport("Client", discoveryPort);
        host.Host("test", [1, 2, 3]);
        var lobby = await Find(client);
        Assert.Equal(1, lobby.Players);
        Assert.True(await client.JoinAsync(lobby));
        await Wait(() => host.Peers.Length == 2);
        var payload = Enumerable.Range(0, 300000).Select(index => (byte)(index % 251)).ToArray();
        client.Send(101, payload, 0, payload.Length);
        LanEvent? received = null;
        await Wait(() =>
        {
            while (host.TryRead(out var item)) if (item.Kind == "Data") received = item;
            return received != null;
        });
        Assert.Equal(client.SelfId, received!.Peer);
        Assert.Equal(payload, received.Data);
        Assert.Equal(new byte[] { 1, 2, 3 }, client.RoomData);
    }

    [Fact]
    public async Task HostRelaysTargetedPacketsWithoutEchoAndUpdatesRoom()
    {
        using var host = new LanTransport("Host", discoveryPort);
        using var first = new LanTransport("First", discoveryPort);
        using var second = new LanTransport("Second", discoveryPort);
        host.Host("relay", []);
        Assert.True(await first.JoinAsync(await Find(first)));
        Assert.True(await second.JoinAsync(await Find(second)));
        await Wait(() => first.Peers.Length == 3 && second.Peers.Length == 3);
        first.Send(121, [9, 8, 7], 0, 3, second.SelfId);
        LanEvent? received = null;
        await Wait(() =>
        {
            while (second.TryRead(out var item)) if (item.Kind == "Data") received = item;
            return received != null;
        });
        Assert.Equal(first.SelfId, received!.Peer);
        while (first.TryRead(out var item)) Assert.NotEqual("Data", item.Kind);
        while (host.TryRead(out var item)) Assert.NotEqual("Data", item.Kind);
        host.SetRoom([7, 6, 5], false);
        await Wait(() => second.RoomData.SequenceEqual(new byte[] { 7, 6, 5 }));
        using var late = new LanTransport("Late", discoveryPort);
        Assert.False(await late.JoinAsync((await Find(late)) with { Open = true }));
    }

    [Fact]
    public async Task DisconnectRemovesPeerAndHostLossClosesClientRoom()
    {
        using var host = new LanTransport("Host", discoveryPort);
        using var client = new LanTransport("Client", discoveryPort);
        host.Host("leave", []);
        Assert.True(await client.JoinAsync(await Find(client)));
        client.Leave();
        await Wait(() => host.Peers.Length == 1);
        Assert.True(await client.JoinAsync(await Find(client)));
        host.Leave();
        await Wait(() => !client.InRoom);
        Assert.Empty(client.Peers);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(65536)]
    public async Task IncompatibleVersionsAndOversizedFramesAreRejected(int frameLength)
    {
        using var host = new LanTransport("Host", discoveryPort);
        using var client = new LanTransport("Client", discoveryPort);
        host.Host("invalid", []);
        var lobby = await Find(client);
        Assert.False(await client.JoinAsync(lobby with { Version = "Different" }));
        using var raw = new TcpClient();
        await raw.ConnectAsync(IPAddress.Parse(lobby.Address), lobby.Port);
        await raw.GetStream().WriteAsync(BitConverter.GetBytes(frameLength));
        var buffer = new byte[1];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.Equal(0, await raw.GetStream().ReadAsync(buffer, timeout.Token));
        Assert.Single(host.Peers);
    }

    [Fact]
    public async Task IdleConnectionsRemainAliveThroughHeartbeat()
    {
        using var host = new LanTransport("Host", discoveryPort);
        using var client = new LanTransport("Client", discoveryPort);
        host.Host("idle", []);
        Assert.True(await client.JoinAsync(await Find(client)));
        await Task.Delay(TimeSpan.FromSeconds(20));
        Assert.True(client.InRoom);
        Assert.Equal(2, host.Peers.Length);
    }
}
