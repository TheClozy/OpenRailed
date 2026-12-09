using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace OpenRailed.Runtime.Compatibility;

public sealed class WebSocketTransport : IGameSessionTransport
{
    private readonly object gate = new();
    private readonly string endpoint;
    private readonly string name;
    private readonly TimeSpan retryDelay;
    private readonly ConcurrentQueue<LanEvent> events = new();
    private readonly Dictionary<int, LanPeer> peers = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<bool>> requests = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly struct OutgoingFrame
    {
        public readonly byte[] Bytes;
        public readonly WebSocketMessageType Type;
        public OutgoingFrame(byte[] bytes, WebSocketMessageType type) { Bytes = bytes; Type = type; }
    }
    private Channel<OutgoingFrame> outgoing;
    private ClientWebSocket socket;
    private bool connecting;
    private bool connected;
    private bool serverSupportsBinary;
    private bool enabled = true;
    private bool disposed;
    private int self;
    private int sequence;
    private int activeJoin;
    private string roomId = "";
    private byte[] room = Array.Empty<byte>();
    private byte[] metadata = Array.Empty<byte>();
    private int slots = 1;
    private LanLobby[] lobbies = Array.Empty<LanLobby>();
    private long queued;
    private long eventBytes;
    public string LastError { get; private set; } = "";
    public bool Connected { get { lock (gate) return connected; } }
    public int SelfId { get { lock (gate) return self; } }
    public bool IsHost => SelfId == 1;
    public bool InRoom => SelfId != 0;
    public byte[] RoomData { get { lock (gate) return room.ToArray(); } }
    public string RoomId { get { lock (gate) return roomId; } }
    public LanPeer[] Peers { get { lock (gate) return peers.Values.OrderBy(peer => peer.Id).ToArray(); } }
    public LanLobby[] Lobbies { get { lock (gate) return lobbies.ToArray(); } }
    public bool DiscoveryEnabled
    {
        get => enabled;
        set
        {
            enabled = value;
            if (!value)
            {
                Leave();
                ClientWebSocket current;
                lock (gate) current = socket;
                current?.Abort();
            }
            else Refresh();
        }
    }

    public WebSocketTransport(string playerName, string endpoint, TimeSpan? retryDelay = null)
    {
        this.retryDelay = retryDelay ?? TimeSpan.FromSeconds(5);
        if (this.retryDelay < TimeSpan.FromMilliseconds(10) || this.retryDelay > TimeSpan.FromSeconds(30)) throw new ArgumentOutOfRangeException(nameof(retryDelay));
        name = OpenRailed.Networking.NetworkPolicy.CleanName(playerName);
        this.endpoint = endpoint;
        _ = Connect();
    }

    public static bool ValidEndpoint(string value)
    {
        return OpenRailed.Networking.NetworkPolicy.ValidEndpoint(value);
    }

    private async Task Connect(int attempt = 1)
    {
        lock (gate)
        {
            if (disposed || !enabled || connecting || connected) return;
            if (!ValidEndpoint(endpoint)) { LastError = "Configure online server\nin launcher Settings."; return; }
            connecting = true;
            LastError = attempt > 1 ? $"The server may be waking up. Connecting ({attempt}/4)…" : "";
            queued = 0;
        }
        var established = false;
        var retry = false;
        var client = new ClientWebSocket();
        client.Options.CollectHttpResponseDetails = true;
        client.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
        var queue = Channel.CreateBounded<OutgoingFrame>(new BoundedChannelOptions(512) { SingleReader = true, SingleWriter = false });
        using var session = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(session.Token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await client.ConnectAsync(new Uri(endpoint), timeout.Token);
            }
            lock (gate) { socket = client; outgoing = queue; }
            var writer = Write(client, queue, session.Token);
            SendPacket(new CloudPacket("Hello", Name: name, Version: CloudProtocol.Version, Binary: true));
            var heartbeat = Heartbeat(session.Token);
            try
            {
                while (client.State == WebSocketState.Open)
                {
                    using var handshake = CancellationTokenSource.CreateLinkedTokenSource(session.Token);
                    if (!established) handshake.CancelAfter(TimeSpan.FromSeconds(10));
                    var packet = await Receive(client, handshake.Token);
                    if (packet is null)
                    {
                        if (!established) throw new IOException("The server closed before accepting the connection.");
                        break;
                    }
                    if (!established && packet.Kind != "Welcome") throw new InvalidDataException(packet.Kind == "Error" ? packet.Message : "Invalid online handshake.");
                    lock (gate) { Handle(packet); established |= connected; }
                }
            }
            finally
            {
                session.Cancel();
                queue.Writer.TryComplete();
                client.Abort();
                await Task.WhenAll(writer, heartbeat);
            }
        }
        catch (Exception error) when (error is WebSocketException or IOException or InvalidDataException or OperationCanceledException or JsonException)
        {
            var rejection = client.HttpResponseHeaders is not null && client.HttpResponseHeaders.TryGetValue("X-OpenRailed-Rejection", out var values) ? values.FirstOrDefault() : "";
            var capacity = client.HttpStatusCode == HttpStatusCode.ServiceUnavailable && rejection == "capacity";
            var addressLimit = client.HttpStatusCode == HttpStatusCode.TooManyRequests && rejection == "address-limit";
            retry = !established && !capacity && !addressLimit && error is not InvalidDataException and not JsonException;
            if (!disposed && enabled) LastError = capacity ? "The online server is full. Try again later." : addressLimit ? "This network has reached the server connection limit. Close another session and try again." : error is InvalidDataException ? error.Message : error is JsonException ? "The server sent an invalid online message." : "Online connection failed. The server may be starting; refresh to try again.";
        }
        finally
        {
            lock (gate)
            {
                connected = false;
                connecting = false;
                serverSupportsBinary = false;
                self = 0;
                peers.Clear();
                room = Array.Empty<byte>();
                lobbies = Array.Empty<LanLobby>();
                if (socket == client) { socket = null; outgoing = null; }
                foreach (var request in requests.Values) request.TrySetResult(false);
                requests.Clear();
                if (established) Queue(new LanEvent("Disconnected", 0, 0, Array.Empty<byte>()));
            }
            client.Dispose();
        }
        if (retry && attempt < 4 && !disposed && enabled)
        {
            LastError = $"The server may be waking up. Retrying ({attempt + 1}/4)…";
            try { await Task.Delay(TimeSpan.FromMilliseconds(retryDelay.TotalMilliseconds * attempt), lifetime.Token); }
            catch (OperationCanceledException) { return; }
            if (!disposed && enabled) await Connect(attempt + 1);
        }
    }

    private static async Task<CloudPacket> Receive(ClientWebSocket client, CancellationToken token)
    {
        using var stream = new MemoryStream();
        var buffer = new byte[16384];
        WebSocketMessageType? messageType = null;
        WebSocketReceiveResult result;
        do
        {
            result = await client.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            if (messageType is null)
            {
                if (result.MessageType is not WebSocketMessageType.Text and not WebSocketMessageType.Binary)
                    throw new InvalidDataException("Invalid online message.");
                messageType = result.MessageType;
            }
            else if (result.MessageType != messageType)
            {
                throw new InvalidDataException("Invalid online message.");
            }
            if (stream.Length + result.Count > CloudProtocol.MaximumMessage) throw new InvalidDataException("Invalid online message.");
            stream.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        if (messageType == WebSocketMessageType.Binary)
        {
            if (!CloudBinaryFrame.TryDecodeData(stream.GetBuffer(), checked((int)stream.Length), out var peer, out var code, out var target, out var payload))
                throw new InvalidDataException("Invalid binary online message.");
            return new CloudPacket("Data", Peer: peer, Code: code, Target: target, Data: payload);
        }
        return JsonSerializer.Deserialize<CloudPacket>(stream.GetBuffer().AsSpan(0, checked((int)stream.Length))) ?? throw new InvalidDataException("Empty online message.");
    }

    private async Task Write(ClientWebSocket client, Channel<OutgoingFrame> queue, CancellationToken token)
    {
        try
        {
            await foreach (var frame in queue.Reader.ReadAllAsync(token))
            {
                Interlocked.Add(ref queued, -frame.Bytes.Length);
                await client.SendAsync(new ArraySegment<byte>(frame.Bytes), frame.Type, true, token);
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException) { client.Abort(); }
    }

    private async Task Heartbeat(CancellationToken token)
    {
        try { while (!token.IsCancellationRequested) { await Task.Delay(10000, token); SendPacket(new CloudPacket("Ping")); } }
        catch (OperationCanceledException) { }
    }

    private void SendPacket(CloudPacket packet) => SendFrame(JsonSerializer.SerializeToUtf8Bytes(packet), WebSocketMessageType.Text);

    private void SendFrame(byte[] bytes, WebSocketMessageType type)
    {
        var queue = outgoing;
        if (queue is null) { LastError = "The online server is not connected."; return; }
        if (Interlocked.Add(ref queued, bytes.Length) > 8 * 1024 * 1024 || !queue.Writer.TryWrite(new OutgoingFrame(bytes, type))) { Interlocked.Add(ref queued, -bytes.Length); LastError = "The online send queue is full."; socket?.Abort(); }
    }

    private void Handle(CloudPacket packet)
    {
        switch (packet.Kind)
        {
            case "Welcome":
                if (packet.Version != CloudProtocol.Version) throw new InvalidDataException("Incompatible online server.");
                LastError = "";
                serverSupportsBinary = packet.Binary;
                connected = true;
                SendPacket(new CloudPacket("Metadata", Slots: slots, Data: metadata));
                break;
            case "List": lobbies = (packet.Lobbies ?? Array.Empty<LanLobby>()).Where(lobby => lobby is not null && lobby.Version == CloudProtocol.Version && lobby.Id is { Length: >= 4 and <= 32 } && lobby.Name is { Length: <= 48 } && lobby.Capacity == 4 && lobby.Players is >= 0 and <= 4).Take(64).ToArray(); break;
            case "Joined":
                if (activeJoin == 0 || packet.Request != activeJoin) break;
                if (packet.Peer <= 0 || packet.Id is not { Length: >= 4 and <= 32 } || packet.Room is not { Length: <= 4096 }) throw new InvalidDataException("Invalid online room.");
                self = packet.Peer;
                roomId = packet.Id;
                room = packet.Room ?? Array.Empty<byte>();
                SetRoster(packet.Peers);
                if (requests.TryRemove(packet.Request, out var joined)) joined.TrySetResult(true);
                Queue(new LanEvent("Joined", self, 0, Array.Empty<byte>()));
                break;
            case "Roster": if (self != 0) SetRoster(packet.Peers); break;
            case "Room": if (self != 0) room = packet.Room ?? Array.Empty<byte>(); break;
            case "Data":
                if (self != 0 && peers.ContainsKey(packet.Peer) && packet.Peer != self && packet.Data is { Length: <= CloudProtocol.MaximumPayload }) Queue(new LanEvent("Data", packet.Peer, packet.Code, packet.Data));
                break;
            case "Closed":
                self = 0;
                activeJoin = 0;
                room = Array.Empty<byte>();
                peers.Clear();
                LastError = packet.Message;
                Queue(new LanEvent("Disconnected", 0, 0, Array.Empty<byte>()));
                break;
            case "Error":
                LastError = packet.Message;
                if (requests.TryRemove(packet.Request, out var failed)) failed.TrySetResult(false);
                Queue(new LanEvent("Error", 0, 0, Array.Empty<byte>()));
                break;
        }
    }

    private void SetRoster(LanPeer[] roster)
    {
        if (roster is null || roster.Length > 4 || roster.Any(peer => peer is null || peer.Id <= 0 || peer.Name is not { Length: >= 1 and <= 32 } || peer.Slots is < 0 or > 4 || peer.Metadata is not { Length: <= 4096 }) || roster.Select(peer => peer.Id).Distinct().Count() != roster.Length || roster.Sum(peer => peer.Slots) > 4 || !roster.Any(peer => peer.Id == self) || !roster.Any(peer => peer.Id == 1)) throw new InvalidDataException("Invalid online roster.");
        var previous = peers.Keys.ToArray();
        peers.Clear();
        foreach (var peer in roster)
        {
            peers.Add(peer.Id, peer with { Name = OpenRailed.Networking.NetworkPolicy.CleanName(peer.Name) });
            if (!previous.Contains(peer.Id) && peer.Id != self) Queue(new LanEvent("PeerJoined", peer.Id, 0, Array.Empty<byte>()));
        }
        foreach (var peer in previous) if (!peers.ContainsKey(peer)) Queue(new LanEvent("PeerLeft", peer, 0, Array.Empty<byte>()));
    }

    public void Refresh()
    {
        if (!Connected) { _ = Connect(); return; }
        SendPacket(new CloudPacket("List"));
    }

    public void Host(string id, byte[] data)
    {
        lock (gate)
        {
            if (!connected || self != 0) throw new IOException("Connect to the online server first.");
            LastError = "";
            activeJoin = Interlocked.Increment(ref sequence);
            SendPacket(new CloudPacket("Host", activeJoin, id, Name: name, Slots: slots, Data: metadata, Room: data));
        }
    }

    public async Task<bool> JoinAsync(LanLobby lobby)
    {
        TaskCompletionSource<bool> result;
        int request;
        lock (gate)
        {
            if (!connected || self != 0 || lobby.Version != CloudProtocol.Version) return false;
            LastError = "";
            request = activeJoin = Interlocked.Increment(ref sequence);
            result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            requests[request] = result;
            SendPacket(new CloudPacket("Join", request, lobby.Id, Slots: slots, Data: metadata));
        }
        var completed = await Task.WhenAny(result.Task, Task.Delay(10000, lifetime.Token));
        if (completed == result.Task) return await result.Task;
        requests.TryRemove(request, out _);
        Leave();
        LastError = "Joining the online game timed out.";
        return false;
    }

    public void SetLocalMetadata(byte[] data, int count)
    {
        if (data.Length > 4096 || count is < 0 or > 4) throw new InvalidDataException("Invalid player metadata.");
        lock (gate) { metadata = data.ToArray(); slots = count; if (connected) SendPacket(new CloudPacket("Metadata", Slots: slots, Data: metadata)); }
    }
    public void SetRoom(byte[] data, bool allowJoin) { if (IsHost) SendPacket(new CloudPacket("Room", Room: data, Open: allowJoin)); }
    public void Send(byte code, byte[] data, int offset, int length, int target = -1)
    {
        if (length < 0 || length > CloudProtocol.MaximumPayload || offset < 0 || offset > data.Length - length) throw new InvalidDataException("Invalid online payload.");
        if (InRoom)
        {
            if (serverSupportsBinary) SendFrame(CloudBinaryFrame.EncodeData(0, code, target, data, offset, length), WebSocketMessageType.Binary);
            else SendPacket(new CloudPacket("Data", Code: code, Target: target, Data: data.AsSpan(offset, length).ToArray()));
        }
    }
    private void Queue(LanEvent value)
    {
        if (Interlocked.Add(ref eventBytes, value.Data.Length) > 32 * 1024 * 1024 || events.Count >= 4096) { socket?.Abort(); throw new IOException("The online receive queue is full."); }
        events.Enqueue(value);
    }
    public bool TryRead(out LanEvent value)
    {
        if (!events.TryDequeue(out value)) return false;
        Interlocked.Add(ref eventBytes, -value.Data.Length);
        return true;
    }
    public void Kick(int peer) { if (IsHost) SendPacket(new CloudPacket("Kick", Peer: peer)); }
    public void Leave()
    {
        lock (gate)
        {
            activeJoin = 0;
            if (connected) SendPacket(new CloudPacket("Leave"));
            self = 0;
            peers.Clear();
            room = Array.Empty<byte>();
            foreach (var request in requests.Values) request.TrySetResult(false);
            requests.Clear();
        }
    }
    public void Dispose()
    {
        disposed = true;
        lifetime.Cancel();
        socket?.Abort();
    }
}
