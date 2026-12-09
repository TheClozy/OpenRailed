using System;
using System.IO;
using System.Threading.Tasks;

namespace OpenRailed.Runtime.Compatibility;

public sealed record LanLobby(string Id, string Name, string Address, int Port, int Players, int Capacity, string Version, bool Open);
public sealed record LanPeer(int Id, string Name, int Slots, byte[] Metadata);
public sealed record LanEvent(string Kind, int Peer, byte Code, byte[] Data);

public interface IGameSessionTransport : IDisposable
{
    bool DiscoveryEnabled { get; set; }
    bool Connected { get; }
    int SelfId { get; }
    bool IsHost { get; }
    bool InRoom { get; }
    byte[] RoomData { get; }
    string RoomId { get; }
    string LastError { get; }
    LanPeer[] Peers { get; }
    LanLobby[] Lobbies { get; }
    void Refresh();
    void Host(string id, byte[] metadata);
    Task<bool> JoinAsync(LanLobby lobby);
    void SetLocalMetadata(byte[] metadata, int slots);
    void SetRoom(byte[] data, bool allowJoin);
    void Send(byte code, byte[] data, int offset, int length, int target = -1);
    bool TryRead(out LanEvent item);
    void Kick(int peer);
    void Leave();
}

public sealed record CloudPacket(string Kind, int Request = 0, string Id = "", string Name = "", int Peer = 0, int Slots = 0, byte Code = 0, int Target = -1, byte[] Data = null, byte[] Room = null, bool Open = true, LanPeer[] Peers = null, LanLobby[] Lobbies = null, string Message = "", string Version = "", bool Binary = false);

public static class CloudProtocol
{
    public const string Version = "OpenRailed-Online-1-473ABEEA";
    public const int MaximumPayload = 4 * 1024 * 1024;
    public const int MaximumMessage = 6 * 1024 * 1024;
}

public static class CloudBinaryFrame
{
    public const int HeaderLength = 10;
    private const byte DataFrameVersion = 1;

    public static byte[] EncodeData(int peer, byte code, int target, byte[] data, int offset, int length)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        if (length < 0 || length > CloudProtocol.MaximumPayload || offset < 0 || offset > data.Length - length)
            throw new InvalidDataException("Invalid binary relay payload.");
        var frame = new byte[HeaderLength + length];
        frame[0] = DataFrameVersion;
        frame[1] = (byte)peer;
        frame[2] = (byte)(peer >> 8);
        frame[3] = (byte)(peer >> 16);
        frame[4] = (byte)(peer >> 24);
        frame[5] = code;
        frame[6] = (byte)target;
        frame[7] = (byte)(target >> 8);
        frame[8] = (byte)(target >> 16);
        frame[9] = (byte)(target >> 24);
        if (length > 0) Buffer.BlockCopy(data, offset, frame, HeaderLength, length);
        return frame;
    }

    public static bool TryDecodeData(byte[] frame, int count, out int peer, out byte code, out int target, out byte[] data)
    {
        peer = 0;
        code = 0;
        target = -1;
        data = Array.Empty<byte>();
        if (frame is null || count < HeaderLength || count > frame.Length || frame[0] != DataFrameVersion) return false;
        var payloadLength = count - HeaderLength;
        if (payloadLength > CloudProtocol.MaximumPayload) return false;
        peer = frame[1] | (frame[2] << 8) | (frame[3] << 16) | (frame[4] << 24);
        code = frame[5];
        target = frame[6] | (frame[7] << 8) | (frame[8] << 16) | (frame[9] << 24);
        if (payloadLength > 0)
        {
            data = new byte[payloadLength];
            Buffer.BlockCopy(frame, HeaderLength, data, 0, payloadLength);
        }
        return true;
    }
}
