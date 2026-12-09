namespace OpenRailed.Runtime.Compatibility;

public sealed class OnlineGameNetwork : LanGameNetwork
{
    public static string Endpoint { get; set; } = "";
    public OnlineGameNetwork(string playerName) : base(new WebSocketTransport(playerName, Endpoint), true) { }
}
