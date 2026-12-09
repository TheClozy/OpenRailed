using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using OpenRailed.Runtime.Compatibility;

namespace OpenRailed.Relay;

public sealed class RelayHub
{
    private readonly object gate = new();
    private readonly object dispatchGate = new();
    private readonly RelayLimits limits;
    private readonly Dictionary<string, int> addresses = new(StringComparer.Ordinal);
    private int reservedConnections;
    private long queuedBytes;
    private long incomingBytes;
    public long QueuedBytes => Interlocked.Read(ref queuedBytes);
    public long IncomingBytes => Interlocked.Read(ref incomingBytes);

    public RelayHub(RelayLimits limits = null)
    {
        this.limits = limits ?? new RelayLimits();
        if (this.limits.MaxConnections is < 1 or > 256 || this.limits.MaxPerAddress is < 1 or > 256
            || this.limits.MaxSessionQueueBytes < 128 || this.limits.MaxQueuedBytes < 128 || this.limits.MaxIncomingBytes < 128
            || this.limits.HelloTimeoutMilliseconds < 50 || this.limits.IdleTimeoutMilliseconds < 50 || this.limits.SendTimeoutMilliseconds < 50)
            throw new ArgumentOutOfRangeException(nameof(limits));
    }

    private sealed record Delivery(Session Recipient, CloudPacket Packet);
    private sealed record Received(CloudPacket Packet, int Reserved);
    private readonly record struct OutgoingFrame(byte[] Bytes, WebSocketMessageType Type);
    private static void Emit(List<Delivery> deliveries, Session recipient, CloudPacket packet) => deliveries.Add(new(recipient, packet));
    private static void Flush(List<Delivery> deliveries)
    {
        Dictionary<CloudPacket, byte[]> jsonCache = null;
        Dictionary<CloudPacket, byte[]> binaryCache = null;
        foreach (var delivery in deliveries)
        {
            if (delivery.Packet.Kind == "Data" && delivery.Recipient.SupportsBinary && delivery.Packet.Data is { } payload)
            {
                binaryCache ??= new Dictionary<CloudPacket, byte[]>();
                if (!binaryCache.TryGetValue(delivery.Packet, out var frame))
                    binaryCache.Add(delivery.Packet, frame = CloudBinaryFrame.EncodeData(delivery.Packet.Peer, delivery.Packet.Code, delivery.Packet.Target, payload, 0, payload.Length));
                delivery.Recipient.Send(frame, WebSocketMessageType.Binary);
                continue;
            }
            jsonCache ??= new Dictionary<CloudPacket, byte[]>();
            if (!jsonCache.TryGetValue(delivery.Packet, out var bytes))
                jsonCache.Add(delivery.Packet, bytes = JsonSerializer.SerializeToUtf8Bytes(delivery.Packet));
            delivery.Recipient.Send(bytes, WebSocketMessageType.Text);
        }
    }
    private readonly Dictionary<string, Room> rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Session> sessions = new();

    private sealed class Room
    {
        public string Id;
        public string Name;
        public byte[] Data;
        public bool Open = true;
        public int NextPeer = 2;
        public readonly Dictionary<int, Session> Members = new();
    }

    private sealed class Session
    {
        private readonly RelayHub owner;
        public readonly string Address;
        public readonly WebSocket Socket;
        public readonly Channel<OutgoingFrame> Outgoing = Channel.CreateBounded<OutgoingFrame>(new BoundedChannelOptions(256) { SingleReader = true, SingleWriter = false });
        public Room Room;
        public string Name = "Player";
        public int Peer;
        public int Slots = 1;
        public byte[] Metadata = Array.Empty<byte>();
        public long Queued;
        public bool Authenticated;
        public bool SupportsBinary;
        public int WindowOperations;
        public long WindowStart = Environment.TickCount64;
        public readonly long AcceptedAt = Environment.TickCount64;
        public Session(RelayHub owner, WebSocket socket, string address) { this.owner = owner; Socket = socket; Address = address; }

        public void Send(byte[] bytes, WebSocketMessageType type = WebSocketMessageType.Text)
        {
            if (Interlocked.Add(ref Queued, bytes.Length) > owner.limits.MaxSessionQueueBytes)
            {
                Interlocked.Add(ref Queued, -bytes.Length);
                Socket.Abort();
                return;
            }
            if (Interlocked.Add(ref owner.queuedBytes, bytes.Length) > owner.limits.MaxQueuedBytes)
            {
                Release(bytes.Length);
                Socket.Abort();
                return;
            }
            if (!Outgoing.Writer.TryWrite(new OutgoingFrame(bytes, type))) { Release(bytes.Length); Socket.Abort(); }
        }

        private void Release(int count)
        {
            Interlocked.Add(ref Queued, -count);
            Interlocked.Add(ref owner.queuedBytes, -count);
        }

        public async Task Write(CancellationToken token)
        {
            try
            {
                await foreach (var frame in Outgoing.Reader.ReadAllAsync(token))
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(owner.limits.SendTimeoutMilliseconds);
                    try { await Socket.SendAsync(frame.Bytes, frame.Type, true, timeout.Token); }
                    finally { Release(frame.Bytes.Length); }
                }
            }
            catch (Exception error) when (error is WebSocketException or OperationCanceledException or ObjectDisposedException) { Socket.Abort(); }
            finally { Outgoing.Writer.TryComplete(); while (Outgoing.Reader.TryRead(out var frame)) Release(frame.Bytes.Length); }
        }
    }

    public sealed class ConnectionLease : IDisposable
    {
        private RelayHub owner;
        internal readonly string Address;
        internal int Claimed;
        internal ConnectionLease(RelayHub owner, string address) { this.owner = owner; Address = address; }
        internal bool BelongsTo(RelayHub hub) => ReferenceEquals(owner, hub);
        public void Dispose() => Interlocked.Exchange(ref owner, null)?.ReleaseConnection(Address);
    }

    public ConnectionLease ReserveConnection(string address, out string rejection)
    {
        lock (gate)
        {
            addresses.TryGetValue(address, out var count);
            rejection = reservedConnections >= limits.MaxConnections ? "capacity" : count >= limits.MaxPerAddress ? "address-limit" : "";
            if (rejection.Length != 0) return null;
            reservedConnections++;
            addresses[address] = count + 1;
            return new ConnectionLease(this, address);
        }
    }

    private void ReleaseConnection(string address)
    {
        lock (gate)
        {
            reservedConnections--;
            if (--addresses[address] == 0) addresses.Remove(address);
        }
    }

    public async Task Serve(WebSocket socket, CancellationToken token, string address = "unknown")
    {
        using var lease = ReserveConnection(address, out _);
        if (lease is null) { socket.Abort(); return; }
        await Serve(socket, token, lease);
    }

    public async Task Serve(WebSocket socket, CancellationToken token, ConnectionLease lease)
    {
        if (!lease.BelongsTo(this) || Interlocked.CompareExchange(ref lease.Claimed, 1, 0) != 0) throw new InvalidOperationException("The connection reservation is invalid or already in use.");
        var session = new Session(this, socket, lease.Address);
        lock (gate) sessions.Add(session);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var writer = session.Write(lifetime.Token);
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                var remaining = session.Authenticated ? limits.IdleTimeoutMilliseconds : limits.HelloTimeoutMilliseconds - (Environment.TickCount64 - session.AcceptedAt);
                if (remaining <= 0) throw new OperationCanceledException("The relay handshake timed out.");
                timeout.CancelAfter(checked((int)remaining));
                var received = await Receive(socket, session.Authenticated ? CloudProtocol.MaximumMessage : 16384, session.Authenticated, timeout.Token);
                if (received is null) break;
                try
                {
                    var deliveries = new List<Delivery>();
                    lock (dispatchGate)
                    {
                        lock (gate) Process(session, received.Packet, deliveries);
                        Flush(deliveries);
                    }
                }
                finally { Interlocked.Add(ref incomingBytes, -received.Reserved); }
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or IOException or InvalidDataException or JsonException or ObjectDisposedException) { }
        finally
        {
            var deliveries = new List<Delivery>();
            lock (dispatchGate)
            {
                lock (gate)
                {
                    Leave(session, deliveries);
                    sessions.Remove(session);

                }
                Flush(deliveries);
            }
            lifetime.Cancel();
            session.Outgoing.Writer.TryComplete();
            socket.Abort();
            await writer;
        }
    }

    private async Task<Received> Receive(WebSocket socket, int maximum, bool allowBinary, CancellationToken token)
    {
        using var message = new MemoryStream();
        var buffer = new byte[Math.Min(16384, maximum)];
        var reserved = 0;
        WebSocketMessageType? messageType = null;
        try
        {
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    Interlocked.Add(ref incomingBytes, -reserved);
                    return null;
                }
                if (messageType is null)
                {
                    if (result.MessageType != WebSocketMessageType.Text && (!allowBinary || result.MessageType != WebSocketMessageType.Binary))
                        throw new InvalidDataException("Invalid relay message.");
                    messageType = result.MessageType;
                }
                else if (result.MessageType != messageType)
                {
                    throw new InvalidDataException("Invalid relay message.");
                }
                if (message.Length + result.Count > maximum) throw new InvalidDataException("Invalid relay message.");
                if (Interlocked.Add(ref incomingBytes, result.Count) > limits.MaxIncomingBytes)
                {
                    Interlocked.Add(ref incomingBytes, -result.Count);
                    throw new InvalidDataException("Relay receive capacity exceeded.");
                }
                reserved += result.Count;
                message.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);
            CloudPacket packet;
            if (messageType == WebSocketMessageType.Binary)
            {
                if (!CloudBinaryFrame.TryDecodeData(message.GetBuffer(), checked((int)message.Length), out var peer, out var code, out var target, out var payload))
                    throw new InvalidDataException("Invalid binary relay message.");
                packet = new CloudPacket("Data", Peer: peer, Code: code, Target: target, Data: payload);
            }
            else
            {
                packet = JsonSerializer.Deserialize<CloudPacket>(message.GetBuffer().AsSpan(0, checked((int)message.Length))) ?? throw new InvalidDataException("Empty relay message.");
            }
            return new Received(packet, reserved);
        }
        catch { Interlocked.Add(ref incomingBytes, -reserved); throw; }
    }

    private void Process(Session session, CloudPacket packet, List<Delivery> deliveries)
    {
        if (Environment.TickCount64 - session.WindowStart > 1000) { session.WindowStart = Environment.TickCount64; session.WindowOperations = 0; }
        if (++session.WindowOperations > 1000) { session.Socket.Abort(); return; }
        void Error(string text) => Emit(deliveries, session, new CloudPacket("Error", packet.Request, Message: text));
        if (packet.Kind == "Hello")
        {
            if (session.Authenticated) { Error("Hello has already been accepted."); return; }
            if (packet.Version != CloudProtocol.Version) { Error("Incompatible OpenRailed version."); return; }
            session.Name = OpenRailed.Networking.NetworkPolicy.CleanName(packet.Name);
            session.SupportsBinary = packet.Binary;
            session.Authenticated = true;
            Emit(deliveries, session, new CloudPacket("Welcome", Version: CloudProtocol.Version, Binary: true));
            SendList(session, deliveries);
            return;
        }
        if (!session.Authenticated) { Error("Connect before joining a game."); return; }
        switch (packet.Kind)
        {
            case "List": SendList(session, deliveries); break;
            case "Ping": Emit(deliveries, session, new CloudPacket("Pong")); break;
            case "Host":
                if (session.Room is not null || rooms.Count >= 64 || packet.Id is not { Length: >= 4 and <= 32 } || packet.Id.Any(character => !char.IsAsciiLetterOrDigit(character)) || packet.Room is not { Length: <= 4096 } || packet.Slots is < 0 or > 4 || packet.Data is not { Length: <= 4096 }) { Error("Invalid room request."); break; }
                if (rooms.ContainsKey(packet.Id)) { Error("This room code is already in use. Try again."); break; }
                var room = new Room { Id = packet.Id, Name = session.Name + "'s game", Data = packet.Room };
                rooms.Add(room.Id, room);
                session.Room = room;
                session.Peer = 1;
                session.Slots = packet.Slots;
                session.Metadata = packet.Data;
                room.Members.Add(1, session);
                Emit(deliveries, session, Joined(session, packet.Request));
                PublishLists(deliveries);
                break;
            case "Join":
                if (session.Room is not null || packet.Id is null || packet.Slots is < 0 or > 4 || packet.Data is not { Length: <= 4096 } || !rooms.TryGetValue(packet.Id, out var target) || !target.Open || target.Members.Values.Sum(member => member.Slots) + packet.Slots > 4 || target.Members.Count >= 4) { Error("The lobby is unavailable or full."); break; }
                session.Room = target;
                session.Peer = target.NextPeer++;
                session.Slots = packet.Slots;
                session.Metadata = packet.Data;
                target.Members.Add(session.Peer, session);
                Emit(deliveries, session, Joined(session, packet.Request));
                BroadcastRoster(target, deliveries);
                PublishLists(deliveries);
                break;
            case "Leave": Leave(session, deliveries); break;
            case "Metadata":
                if (packet.Data is not { Length: <= 4096 } || packet.Slots is < 0 or > 4) { Error("Invalid player data."); break; }
                if (session.Room is { } current && current.Members.Values.Where(member => member != session).Sum(member => member.Slots) + packet.Slots > 4) { Error("The game supports four local players in total."); break; }
                session.Metadata = packet.Data;
                session.Slots = packet.Slots;
                if (session.Room is not null) { BroadcastRoster(session.Room, deliveries); PublishLists(deliveries); }
                break;
            case "Room":
                if (session.Peer != 1 || session.Room is null || packet.Room is not { Length: <= 4096 }) { Error("Only the host can update the lobby."); break; }
                session.Room.Data = packet.Room;
                session.Room.Open = packet.Open;
                var roomUpdate = new CloudPacket("Room", Room: packet.Room, Open: packet.Open);
                foreach (var member in session.Room.Members.Values) Emit(deliveries, member, roomUpdate);
                PublishLists(deliveries);
                break;
            case "Data":
                if (packet.Data is not { Length: <= CloudProtocol.MaximumPayload }) { Error("Invalid game payload."); break; }
                if (session.Room is null) break;
                var gameData = new CloudPacket("Data", Peer: session.Peer, Code: packet.Code, Target: packet.Target, Data: packet.Data);
                foreach (var member in session.Room.Members.Values)
                    if (member != session && (packet.Target == -1 || packet.Target == member.Peer)) Emit(deliveries, member, gameData);
                break;
            case "Kick":
                if (session.Peer == 1 && session.Room is not null && packet.Peer != 1 && session.Room.Members.TryGetValue(packet.Peer, out var kicked)) Leave(kicked, deliveries);
                break;
            default: Error("Unknown relay operation."); break;
        }
    }

    private static CloudPacket Joined(Session session, int request) => new("Joined", request, Id: session.Room.Id, Peer: session.Peer, Room: session.Room.Data, Open: session.Room.Open, Peers: Roster(session.Room));
    private static LanPeer[] Roster(Room room) => room.Members.Values.OrderBy(member => member.Peer).Select(member => new LanPeer(member.Peer, member.Name, member.Slots, member.Metadata)).ToArray();
    private static void BroadcastRoster(Room room, List<Delivery> deliveries)
    {
        var packet = new CloudPacket("Roster", Peers: Roster(room));
        foreach (var member in room.Members.Values) Emit(deliveries, member, packet);
    }

    private CloudPacket LobbyList() => new("List", Lobbies: rooms.Values.Select(room => new LanLobby(room.Id, room.Name, "", 0, room.Members.Values.Sum(member => member.Slots), 4, CloudProtocol.Version, room.Open)).ToArray());
    private void SendList(Session session, List<Delivery> deliveries) => Emit(deliveries, session, LobbyList());
    private void PublishLists(List<Delivery> deliveries)
    {
        var packet = LobbyList();
        foreach (var session in sessions.Where(session => session.Authenticated && session.Room is null)) Emit(deliveries, session, packet);
    }

    private void Leave(Session session, List<Delivery> deliveries)
    {
        var room = session.Room;
        if (room is null) return;
        var wasHost = session.Peer == 1;
        room.Members.Remove(session.Peer);
        session.Room = null;
        session.Peer = 0;
        Emit(deliveries, session, new CloudPacket("Closed", Message: "You left the online game."));
        if (wasHost)
        {
            rooms.Remove(room.Id);
            foreach (var member in room.Members.Values.ToArray())
            {
                member.Room = null;
                member.Peer = 0;
                Emit(deliveries, member, new CloudPacket("Closed", Message: "The online host disconnected."));
            }
            room.Members.Clear();
        }
        else BroadcastRoster(room, deliveries);
        PublishLists(deliveries);
    }
}
