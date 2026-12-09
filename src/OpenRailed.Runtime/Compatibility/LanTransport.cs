using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace OpenRailed.Runtime.Compatibility;

public sealed class LanTransport : IGameSessionTransport
{
    public const int DiscoveryPort = 27741;
    public const string ProtocolVersion = "OpenRailed-LAN-1-473ABEEA";
    private const int MaximumFrame = 8 * 1024 * 1024;
    public const int MaximumHelloFrame = 16 * 1024;
    private int pendingHandshakes;
    private readonly object gate = new();
    private readonly ConcurrentQueue<LanEvent> events = new();
    private readonly Dictionary<int, Connection> connections = new();
    private readonly Dictionary<int, LanPeer> peers = new();
    private readonly Dictionary<string, (LanLobby Lobby, long Seen)> lobbies = new();
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource session = new();
    private readonly UdpClient discovery;
    private readonly string query = Guid.NewGuid().ToString("N");
    private UdpClient responder;
    private TcpListener listener;
    private string roomId = "";
    private string roomName = "";
    private byte[] roomData = Array.Empty<byte>();
    private byte[] localMetadata = Array.Empty<byte>();
    private int localSlots = 1;
    private readonly string localName;
    private readonly int discoveryPort;
    private int self;
    private int port;
    private bool hosting;
    private bool open = true;
    private long queuedBytes;
    private int queuedEvents;
    private bool disposed;
    public bool DiscoveryEnabled { get; set; } = true;
    public bool Connected => !disposed;

    public LanTransport(string playerName, int discoveryPort = DiscoveryPort)
    {
        this.discoveryPort = discoveryPort;
        localName = OpenRailed.Networking.NetworkPolicy.CleanName(playerName);
        discovery = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        _ = DiscoverLoop();
        _ = QueryLoop();
    }

    public int SelfId { get { lock (gate) return self; } }
    public bool IsHost { get { lock (gate) return hosting; } }
    public bool InRoom { get { lock (gate) return self != 0; } }
    public byte[] RoomData { get { lock (gate) return roomData.ToArray(); } }
    public string RoomId { get { lock (gate) return roomId; } }
    public string LastError { get; private set; } = "";
    public LanPeer[] Peers { get { lock (gate) return peers.Values.OrderBy(peer => peer.Id).ToArray(); } }

    public LanLobby[] Lobbies
    {
        get
        {
            lock (gate)
            {
                var expired = lobbies.Where(pair => Environment.TickCount64 - pair.Value.Seen > 6500).Select(pair => pair.Key).ToArray();
                foreach (var id in expired) lobbies.Remove(id);
                return lobbies.Values.Select(value => value.Lobby).OrderBy(lobby => lobby.Name).ToArray();
            }
        }
    }

    public void Refresh() => _ = SendQuery();

    public void Host(string id, byte[] metadata)
    {
        Leave();
        lock (gate)
        {
            roomId = id;
            roomName = localName + "'s game";
            roomData = metadata.ToArray();
            hosting = true;
            open = true;
            self = 1;
            peers[1] = new LanPeer(1, localName, localSlots, localMetadata);
            listener = new TcpListener(IPAddress.Any, 0);
            listener.Start(4);
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            responder = new UdpClient(AddressFamily.InterNetwork);
            responder.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            responder.Client.Bind(new IPEndPoint(IPAddress.Any, discoveryPort));
            _ = AcceptLoop(session.Token);
            _ = RespondLoop(responder, session.Token);
        }
        Queue(new LanEvent("Joined", 1, 0, Array.Empty<byte>()));
    }

    public async Task<bool> JoinAsync(LanLobby lobby)
    {
        Leave();
        if (lobby.Version != ProtocolVersion || !lobby.Open || lobby.Players >= lobby.Capacity) return false;
        var tokenSource = session;
        var client = new TcpClient { NoDelay = true };
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(tokenSource.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(7));
            await client.ConnectAsync(IPAddress.Parse(lobby.Address), lobby.Port, timeout.Token);
            var connection = new Connection(client, tokenSource.Token);
            await WriteFrame(client.GetStream(), new Frame("Hello", ProtocolVersion, lobby.Id, 0, 0, 0, localName, localSlots, localMetadata, null, null), timeout.Token);
            var welcome = await ReadFrame(client.GetStream(), timeout.Token);
            if (welcome.Kind != "Welcome" || welcome.Version != ProtocolVersion || welcome.Room != lobby.Id || welcome.Peer is < 2 or > 4 || !ValidRoster(welcome.Peers)) throw new InvalidDataException("Incompatible or full LAN lobby.");
            lock (gate)
            {
                if (session != tokenSource || tokenSource.IsCancellationRequested) throw new OperationCanceledException();
                self = welcome.Peer;
                roomId = lobby.Id;
                roomData = welcome.Data ?? Array.Empty<byte>();
                foreach (var peer in welcome.Peers) peers[peer.Id] = peer with { Name = OpenRailed.Networking.NetworkPolicy.CleanName(peer.Name) };
                connections[1] = connection;
            }
            Queue(new LanEvent("Joined", self, 0, Array.Empty<byte>()));
            connection.Send(Packet("Ping"));
            _ = ReceiveLoop(connection, 1, tokenSource.Token);
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or SocketException or OperationCanceledException or JsonException or FormatException)
        {
            client.Dispose();
            lock (gate)
            {
                if (session == tokenSource)
                {
                    LastError = exception.Message;
                    Leave();
                }
            }
            return false;
        }
    }

    public void SetLocalMetadata(byte[] metadata, int slots)
    {
        if (metadata.Length > 4096 || slots is < 0 or > 4) throw new InvalidDataException("Invalid player metadata.");
        lock (gate)
        {
            localMetadata = metadata.ToArray();
            localSlots = slots;
            if (self == 0) return;
            peers[self] = new LanPeer(self, localName, slots, localMetadata);
            if (hosting) BroadcastRoster();
            else SendTo(1, Packet("Metadata", data: localMetadata, slots: slots));
        }
    }

    public void SetRoom(byte[] data, bool allowJoin)
    {
        if (data.Length > 4096) throw new InvalidDataException("Invalid room metadata.");
        lock (gate)
        {
            if (!hosting) return;
            roomData = data.ToArray();
            open = allowJoin;
            foreach (var connection in connections.Values.ToArray()) connection.Send(Packet("Room", data: roomData));
        }
    }

    public void Send(byte code, byte[] data, int offset, int length, int target = -1)
    {
        if (length < 0 || length > MaximumFrame / 2 || offset < 0 || offset > data.Length - length) throw new InvalidDataException("Invalid LAN payload length.");
        lock (gate)
        {
            if (self == 0) return;
            var frame = Packet("Data", code, data.AsSpan(offset, length).ToArray(), target);
            if (hosting)
            {
                foreach (var peer in connections.Keys.ToArray()) if (target == -1 || target == peer) SendTo(peer, frame);
            }
            else SendTo(1, frame);
        }
    }

    public bool TryRead(out LanEvent item)
    {
        if (!events.TryDequeue(out item)) return false;
        Interlocked.Add(ref queuedBytes, -item.Data.Length);
        Interlocked.Decrement(ref queuedEvents);
        return true;
    }

    public void Kick(int peer)
    {
        lock (gate)
        {
            if (hosting && connections.TryGetValue(peer, out var connection)) connection.Dispose();
        }
    }

    public void Leave()
    {
        lock (gate)
        {
            session.Cancel();
            session.Dispose();
            session = new CancellationTokenSource();
            foreach (var connection in connections.Values) connection.Dispose();
            connections.Clear();
            peers.Clear();
            listener?.Stop();
            responder?.Dispose();
            listener = null;
            responder = null;
            self = 0;
            hosting = false;
            roomId = "";
            roomData = Array.Empty<byte>();
            while (TryRead(out _)) { }
        }
    }

    private Frame Packet(string kind, byte code = 0, byte[] data = null, int target = -1, int slots = 0) => new(kind, ProtocolVersion, roomId, self, target, code, localName, slots, data, null, null);

    private void Queue(LanEvent item)
    {
        var bytes = Interlocked.Add(ref queuedBytes, item.Data.Length);
        var count = Interlocked.Increment(ref queuedEvents);
        if (bytes > 32 * 1024 * 1024 || count > 2048)
        {
            Interlocked.Add(ref queuedBytes, -item.Data.Length);
            Interlocked.Decrement(ref queuedEvents);
            throw new IOException("LAN receive queue exceeded its limit.");
        }
        events.Enqueue(item);
    }

    private void SendTo(int peer, Frame frame)
    {
        if (connections.TryGetValue(peer, out var connection)) connection.Send(frame);
    }

    private void BroadcastRoster()
    {
        var frame = Packet("Roster") with { Peers = peers.Values.OrderBy(peer => peer.Id).ToArray() };
        foreach (var connection in connections.Values.ToArray()) connection.Send(frame);
    }

    private async Task AcceptLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(token);
                if (Interlocked.Increment(ref pendingHandshakes) > 8)
                {
                    Interlocked.Decrement(ref pendingHandshakes);
                    client.Dispose();
                    continue;
                }
                _ = AcceptClient(client, token);
            }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException) { break; }
        }
    }

    private async Task AcceptClient(TcpClient client, CancellationToken token)
    {
        Connection connection = null;
        var id = 0;
        var pending = true;
        try
        {
            client.NoDelay = true;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(7));
            var hello = await ReadFrame(client.GetStream(), timeout.Token, MaximumHelloFrame);
            lock (gate)
            {
                if (!hosting || token.IsCancellationRequested || hello.Kind != "Hello" || hello.Version != ProtocolVersion || hello.Room != roomId || !open || peers.Count >= 4 || !ValidPeer(new LanPeer(2, hello.Name, hello.Slots, hello.Data)) || peers.Values.Sum(peer => peer.Slots) + hello.Slots > 4) throw new InvalidDataException("Incompatible or full LAN lobby.");
                id = Enumerable.Range(2, 3).First(candidate => !peers.ContainsKey(candidate));
                connection = new Connection(client, token);
                peers[id] = new LanPeer(id, OpenRailed.Networking.NetworkPolicy.CleanName(hello.Name), hello.Slots, hello.Data);
                connections[id] = connection;
                connection.Send(Packet("Welcome", data: roomData) with { Peer = id, Peers = peers.Values.OrderBy(peer => peer.Id).ToArray() });
                BroadcastRoster();
            }
            Interlocked.Decrement(ref pendingHandshakes);
            pending = false;
            Queue(new LanEvent("PeerJoined", id, 0, Array.Empty<byte>()));
            await ReceiveLoop(connection, id, token);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or SocketException or OperationCanceledException or ObjectDisposedException or JsonException)
        {
            connection?.Dispose();
            client.Dispose();
        }
        finally { if (pending) Interlocked.Decrement(ref pendingHandshakes); }
    }

    private async Task ReceiveLoop(Connection connection, int peerId, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(18));
                var frame = await ReadFrame(connection.Client.GetStream(), timeout.Token);
                lock (gate)
                {
                    if (!connections.TryGetValue(peerId, out var current) || current != connection) break;
                    if (frame.Version != ProtocolVersion || frame.Room != roomId) throw new InvalidDataException("LAN session mismatch.");
                    if (frame.Kind == "Ping") continue;
                    if (frame.Kind == "Data")
                    {
                        if (frame.Data == null || frame.Target < -1 || frame.Target > 4) throw new InvalidDataException("Invalid LAN data.");
                        var sender = hosting ? peerId : frame.Peer;
                        if (!peers.ContainsKey(sender)) throw new InvalidDataException("Unknown LAN sender.");
                        if (frame.Target == -1 || frame.Target == self) Queue(new LanEvent("Data", sender, frame.Code, frame.Data));
                        if (hosting)
                            foreach (var target in connections.Keys.ToArray()) if (target != peerId && (frame.Target == -1 || frame.Target == target)) SendTo(target, frame with { Peer = peerId });
                    }
                    else if (hosting && frame.Kind == "Metadata")
                    {
                        var updated = new LanPeer(peerId, peers[peerId].Name, frame.Slots, frame.Data);
                        if (!ValidPeer(updated) || peers.Values.Where(peer => peer.Id != peerId).Sum(peer => peer.Slots) + updated.Slots > 4) throw new InvalidDataException("Too many LAN players.");
                        peers[peerId] = updated;
                        BroadcastRoster();
                    }
                    else if (!hosting && frame.Kind == "Roster")
                    {
                        if (!ValidRoster(frame.Peers) || !frame.Peers.Any(peer => peer.Id == self)) throw new InvalidDataException("Invalid LAN roster.");
                        var old = peers.Keys.ToArray();
                        peers.Clear();
                        foreach (var peer in frame.Peers) peers[peer.Id] = peer with { Name = OpenRailed.Networking.NetworkPolicy.CleanName(peer.Name) };
                        foreach (var peer in peers.Keys.Except(old)) Queue(new LanEvent("PeerJoined", peer, 0, Array.Empty<byte>()));
                        foreach (var peer in old.Except(peers.Keys)) Queue(new LanEvent("PeerLeft", peer, 0, Array.Empty<byte>()));
                    }
                    else if (!hosting && frame.Kind == "Room")
                    {
                        if (frame.Data == null || frame.Data.Length > 4096) throw new InvalidDataException("Invalid room metadata.");
                        roomData = frame.Data;
                        Queue(new LanEvent("Room", 1, 0, roomData));
                    }
                    else throw new InvalidDataException("Unexpected LAN message.");
                }
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or SocketException or OperationCanceledException or ObjectDisposedException or JsonException)
        {
            if (!token.IsCancellationRequested) LastError = exception.Message;
        }
        finally
        {
            connection.Dispose();
            lock (gate)
            {
                if (connections.TryGetValue(peerId, out var current) && current == connection)
                {
                    connections.Remove(peerId);
                    peers.Remove(peerId);
                    if (hosting)
                    {
                        BroadcastRoster();
                        Queue(new LanEvent("PeerLeft", peerId, 0, Array.Empty<byte>()));
                    }
                    else
                    {
                        self = 0;
                        peers.Clear();
                        roomData = Array.Empty<byte>();
                        Queue(new LanEvent("Disconnected", peerId, 0, Array.Empty<byte>()));
                    }
                }
            }
        }
    }

    private static bool ValidPeer(LanPeer peer) => peer != null && peer.Id is >= 1 and <= 4 && peer.Slots is >= 0 and <= 4 && peer.Name is { Length: > 0 and <= 32 } && peer.Metadata is { Length: <= 4096 };
    private static bool ValidRoster(LanPeer[] roster) => roster is { Length: >= 1 and <= 4 } && roster.All(ValidPeer) && roster.Select(peer => peer.Id).Distinct().Count() == roster.Length && roster.Count(peer => peer.Id == 1) == 1 && roster.Sum(peer => peer.Slots) <= 4;

    private async Task QueryLoop()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                if (DiscoveryEnabled) await SendQuery();
                await Task.Delay(2000, lifetime.Token);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task SendQuery()
    {
        var bytes = Encoding.ASCII.GetBytes("ORLAN1?" + query);
        foreach (var address in new[] { IPAddress.Broadcast, IPAddress.Loopback })
        {
            try { await discovery.SendAsync(bytes, new IPEndPoint(address, discoveryPort), lifetime.Token); }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException) { LastError = "Discovery send: " + exception.Message; }
        }
    }

    private async Task DiscoverLoop()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                UdpReceiveResult response;
                try { response = await discovery.ReceiveAsync(lifetime.Token); }
                catch (SocketException) when (!lifetime.IsCancellationRequested) { continue; }
                if (!DiscoveryEnabled) continue;
                if (response.Buffer.Length > 2048) continue;
                try
                {
                    var message = JsonSerializer.Deserialize<Advertisement>(response.Buffer);
                    var lobby = message?.Lobby;
                    if (message?.Query != query || lobby == null || lobby.Version != ProtocolVersion || lobby.Id is not { Length: > 0 and <= 32 } || lobby.Name is not { Length: > 0 and <= 48 } || lobby.Port is < 1 or > 65535 || lobby.Players is < 0 or > 4 || lobby.Capacity != 4) continue;
                    lock (gate)
                    {
                        if (lobbies.Count >= 64 && !lobbies.ContainsKey(lobby.Id)) continue;
                        lobbies[lobby.Id] = (lobby with { Address = response.RemoteEndPoint.Address.ToString() }, Environment.TickCount64);
                    }
                }
                catch (JsonException exception) { LastError = "Discovery response: " + exception.Message; }
            }
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException) { LastError = "Discovery receive: " + exception.Message; }
    }

    private async Task RespondLoop(UdpClient socket, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                UdpReceiveResult request;
                try { request = await socket.ReceiveAsync(token); }
                catch (SocketException) when (!token.IsCancellationRequested) { continue; }
                if (request.Buffer.Length != 39 || !Encoding.ASCII.GetString(request.Buffer, 0, 7).Equals("ORLAN1?", StringComparison.Ordinal)) continue;
                LanLobby lobby;
                lock (gate) lobby = new LanLobby(roomId, roomName, "", port, peers.Values.Sum(peer => peer.Slots), 4, ProtocolVersion, open);
                var response = JsonSerializer.SerializeToUtf8Bytes(new Advertisement(Encoding.ASCII.GetString(request.Buffer, 7, 32), lobby));
                await socket.SendAsync(response, request.RemoteEndPoint, token);
            }
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException) { LastError = "Discovery host: " + exception.Message; }
    }

    private static async Task<Frame> ReadFrame(NetworkStream stream, CancellationToken token, int maximum = MaximumFrame)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, token);
        var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > maximum) throw new InvalidDataException("Invalid LAN frame length.");
        var data = new byte[length];
        await stream.ReadExactlyAsync(data, token);
        return JsonSerializer.Deserialize<Frame>(data) ?? throw new InvalidDataException("Empty LAN frame.");
    }

    private static async Task WriteFrame(NetworkStream stream, Frame frame, CancellationToken token)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(frame);
        if (data.Length > MaximumFrame) throw new InvalidDataException("LAN frame exceeds size limit.");
        var header = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header, data.Length);
        await stream.WriteAsync(header, token);
        await stream.WriteAsync(data, token);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Leave();
        lifetime.Cancel();
        discovery.Dispose();
        lifetime.Dispose();
    }

    private sealed record Advertisement(string Query, LanLobby Lobby);
    private sealed record Frame(string Kind, string Version, string Room, int Peer, int Target, byte Code, string Name, int Slots, byte[] Data, LanPeer[] Peers, string Error);

    private sealed class Connection : IDisposable
    {
        public TcpClient Client { get; }
        private readonly Channel<Frame> outgoing = Channel.CreateBounded<Frame>(new BoundedChannelOptions(256) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        private readonly CancellationTokenSource stop;
        private long pendingBytes;

        public Connection(TcpClient client, CancellationToken token)
        {
            Client = client;
            stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            _ = WriteLoop();
        }

        public void Send(Frame frame)
        {
            var size = frame.Data?.Length ?? 0;
            if (Interlocked.Add(ref pendingBytes, size) > 16 * 1024 * 1024 || !outgoing.Writer.TryWrite(frame))
            {
                Interlocked.Add(ref pendingBytes, -size);
                Dispose();
            }
        }

        private async Task WriteLoop()
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    using var heartbeat = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    heartbeat.CancelAfter(3000);
                    try
                    {
                        if (!await outgoing.Reader.WaitToReadAsync(heartbeat.Token)) break;
                    }
                    catch (OperationCanceledException) when (!stop.IsCancellationRequested)
                    {
                        if (lastFrame != null) await WriteFrame(Client.GetStream(), lastFrame with { Kind = "Ping", Data = null, Peers = null }, stop.Token);
                        continue;
                    }
                    while (outgoing.Reader.TryRead(out var frame))
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                        timeout.CancelAfter(7000);
                        await WriteFrame(Client.GetStream(), frame, timeout.Token);
                        lastFrame = frame;
                        Interlocked.Add(ref pendingBytes, -(frame.Data?.Length ?? 0));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or SocketException or OperationCanceledException or ObjectDisposedException) { Dispose(); }
        }

        private Frame lastFrame;
        public void Dispose()
        {
            if (!stop.IsCancellationRequested) stop.Cancel();
            outgoing.Writer.TryComplete();
            Client.Dispose();
        }
    }
}
