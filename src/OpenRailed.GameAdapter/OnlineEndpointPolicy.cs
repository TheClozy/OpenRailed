using System.Net;

namespace OpenRailed.GameAdapter;

public static class OnlineEndpointPolicy
{
    public static bool IsValid(string value)
    {
        return OpenRailed.Networking.NetworkPolicy.ValidEndpoint(value);
    }
}
