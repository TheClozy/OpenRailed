using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using GameEngine;
using L;
using i;

namespace OpenRailed.Runtime.Compatibility;

public class LanGameNetwork : iQ
{
    private readonly IGameSessionTransport transport;
    private readonly JsonSerializerOptions json = new() { IncludeFields = true };
    private iN room;
    private bool connecting;
    private bool connected = true;
    private int error;
    private bool disposed;
    private static WeakReference<LanGameNetwork> active;
    public static Action<bool> DiscoveryStateChanged { get; set; }
    public static string LocalPlayerName { get; set; } = "Player";
    public LanLobby SelectedLobby { get; set; }
    public string LastError => transport.LastError;
    public LanLobby[] Lobbies => transport.Lobbies;
    public int SentPackets { get; private set; }
    public int ReceivedPackets { get; private set; }
    public bool IsOnline { get; }
    public bool ConnectionReady => transport.Connected;
    public iK Property_F_E11BA1BA { get; private set; }
    public iK Property_A_F7E8F190 { set => Property_F_E11BA1BA = value; }
    public ik Property_f_518BD82E { get; private set; }
    public ik Property_A_7D820773 { set => Property_f_518BD82E = value; }
    public iL Property_G_BBE05F0A { get; private set; }
    public iL Property_A_21280A37 { set => Property_G_BBE05F0A = value; }
    public string Property_I_48D538F7 => IsOnline ? "OpenRailed Online" : "LAN";

    public LanGameNetwork(string playerName) : this(new LanTransport(playerName), false) { }

    protected LanGameNetwork(IGameSessionTransport transport, bool online)
    {
        this.transport = transport;
        IsOnline = online;
        active = new WeakReference<LanGameNetwork>(this);
        DiscoveryStateChanged?.Invoke(!online);
    }
    public static void SetForeground(bool foreground)
    {
        if (active == null || !active.TryGetTarget(out var network) || network.disposed) return;
        network.transport.DiscoveryEnabled = foreground;
        if (!foreground) { network.a(); network.connected = false; }
        DiscoveryStateChanged?.Invoke(foreground);
    }
    public void Refresh() { connected = true; transport.Refresh(); }
    public iQ A(bool alternate) => this;
    public Task<bool> A(string region, bool refresh) { connected = true; return Task.FromResult(transport.Connected); }
    public bool A() => connected && transport.Connected;
    public bool c() => transport.IsHost && transport.InRoom;
    public bool A(int peer) => peer == 1 && transport.InRoom;
    public int C() => error;
    public int E() => transport.InRoom ? 1 : -1;
    public int J() => transport.InRoom ? transport.SelfId : -1;
    public int j() => Array.FindIndex(transport.Peers, peer => peer.Id == transport.SelfId);
    public int e() => 4;
    public char g() => 'x';
    public string A(char region) => IsOnline ? "Online" : "LAN";
    public string d() => Guid.NewGuid().ToString("N")[..4];
    public il b() => connecting || IsOnline && room != null && !transport.InRoom && error == 0 ? il.aZG : transport.InRoom ? il.aZf : A() ? il.aZF : il.aZI;
    public iN K() => room;
    public IEnumerable<io> h() => Array.Empty<io>();
    public void l() { }
    public void m() { }
    public void H() { }
    public void A(Action<bool> callback) => callback(true);
    public bool A(string region) => true;
    public void C(int value) { }
    public void M() => a();
    public void i() => a();
    public bool a(int slots) => SelectedLobby != null && StartJoin();
    public bool B(int slots) => A(d(), slots);
    public void D() { disposed = true; connected = false; transport.Dispose(); DiscoveryStateChanged?.Invoke(false); }

    public void a()
    {
        transport.Leave();
        room = null;
        connecting = false;
    }

    public bool A(string code, int slots)
    {
        try
        {
            connected = true;
            room = new iN { aZS = (IsOnline ? "online-" : "lan-") + code, aZt = code, aZR = 4, aZq = 4, aZr = slots, aZs = true, aZT = true, aZV = im.aZn, aZu = GameMode.EndlessRouge, aZv = iM.aZi };
            transport.Host(code, JsonSerializer.SerializeToUtf8Bytes(room, json));
            global::H.HE.E();
            error = 0;
            return true;
        }
        catch (Exception exception) when (exception is IOException or System.Net.Sockets.SocketException)
        {
            Console.WriteLine("LAN host failed: " + exception.Message);
            error = 32765;
            a();
            return false;
        }
    }

    public void a(string code)
    {
        if (connecting) return;
        if (SelectedLobby is null || SelectedLobby.Id != code)
        {
            if (!IsOnline || !SessionCodeInput.TryNormalize(code, out var id)) { error = 32765; return; }
            SelectedLobby = new LanLobby(id, "Session " + id, "", 0, 0, 4, CloudProtocol.Version, true);
        }
        StartJoin();
    }

    private bool StartJoin()
    {
        if (connecting) return false;
        connecting = true;
        _ = Join();
        return true;
    }

    private async Task Join()
    {
        var success = await transport.JoinAsync(SelectedLobby);
        error = success ? 0 : 32765;
        connecting = false;
    }

    public bool A(iN value)
    {
        if (!transport.IsHost) return false;
        room = value;
        transport.SetRoom(JsonSerializer.SerializeToUtf8Bytes(room, json), value.aZT && value.aZV is im.aZn or im.aZp);
        return true;
    }

    public void B()
    {
        if (!transport.InRoom) NativeLanMenu.Poll(this);
        if (transport.InRoom)
        {
            var bytes = transport.RoomData;
            if (bytes.Length > 0 && !transport.IsHost)
            {
                var candidate = JsonSerializer.Deserialize<iN>(bytes, json);
                if (candidate != null && candidate.aZR == 4 && candidate.aZr is >= 0 and <= 4 && Enum.IsDefined(typeof(im), candidate.aZV) && Enum.IsDefined(typeof(GameMode), candidate.aZu)) room = candidate;
            }
            if (room != null) room.aZr = transport.Peers.Sum(peer => peer.Slots);
        }
        while (transport.TryRead(out var item))
        {
            if (item.Kind == "Data") { ReceivedPackets++; Property_F_E11BA1BA?.Invoke(item.Code, item.Peer, item.Data, item.Data.Length); }
            else if (item.Kind is "PeerJoined" or "Joined") Property_f_518BD82E?.Invoke(item.Peer);
            else if (item.Kind == "PeerLeft") Property_G_BBE05F0A?.Invoke(item.Peer);
            else if (item.Kind == "Disconnected") { room = null; connected = false; }
            else if (item.Kind == "Error") { error = 32765; }
        }
    }

    public global::i.@in b(int id)
    {
        var peer = transport.Peers.FirstOrDefault(peer => peer.Id == id);
        return peer == null ? null : new global::i.@in { aZX = peer.Id, aZw = peer.Name, aZW = peer.Id == transport.SelfId, aZY = peer.Id == 1, aZx = (IsOnline ? "Online_" : "LAN_") + peer.Id, aZy = true };
    }

    public IReadOnlyCollection<global::i.@in> L() => transport.Peers.Select(peer => b(peer.Id)).ToArray();

    public IReadOnlyCollection<Ls> k()
    {
        var players = new List<Ls>();
        foreach (var peer in transport.Peers)
        {
            if (peer.Metadata.Length == 0) continue;
            try
            {
                using var stream = new MemoryStream(peer.Metadata);
                using var reader = new BinaryReader(stream);
                var count = reader.ReadInt32();
                if (count != peer.Slots || count is < 0 or > 4) throw new InvalidDataException("Invalid LAN player count.");
                for (var index = 0; index < count; index++)
                {
                    var player = new Ls();
                    player.A(reader);
                    player.ByY = peer.Id;
                    player.ByX = peer.Name;
                    player.Byy = peer.Id == transport.SelfId;
                    player.Byx = peer.Id == 1;
                    players.Add(player);
                }
                if (stream.Position != stream.Length) throw new InvalidDataException("Invalid LAN player metadata.");
            }
            catch (IOException) { transport.Kick(peer.Id); }
        }
        return players;
    }

    public void A(IReadOnlyCollection<Ls> players)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(players.Count);
        foreach (var player in players)
        {
            player.ByY = transport.SelfId;
            player.ByX = b(transport.SelfId)?.aZw ?? "Player";
            player.Byy = true;
            player.Byx = transport.IsHost;
            player.A(writer);
        }
        transport.SetLocalMetadata(stream.ToArray(), players.Count);
    }

    public void A(byte code, byte[] bytes, int offset, int length, bool reliable) { SentPackets++; transport.Send(code, bytes, offset, length); }
    public void A(byte code, byte[] bytes, int offset, int length, bool reliable, int peer) { SentPackets++; transport.Send(code, bytes, offset, length, peer); }
    public void a(byte code, byte[] bytes, int offset, int length, bool reliable) => A(code, bytes, offset, length, reliable);
    public void a(byte code, byte[] bytes, int offset, int length, bool reliable, int peer) => A(code, bytes, offset, length, reliable, peer);
    public void A(byte code, byte[] bytes, bool reliable) => A(code, bytes, 0, bytes.Length, reliable);
}
