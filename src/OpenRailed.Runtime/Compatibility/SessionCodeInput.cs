using System;
using System.Linq;

namespace OpenRailed.Runtime.Compatibility;

public static class SessionCodeInput
{

    public static bool TryNormalize(string value, out string room)
    {
        room = (value ?? "").Trim().ToLowerInvariant();
        if (room.Length == 5 && room[4] == 'x') room = room.Substring(0, 4);
        if (room.Length == 4 && room.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f')) return true;
        room = "";
        return false;
    }

}
