using OpenRailed.Core.Input;

namespace OpenRailed.Mobile;

internal static class MobileInputDevices
{
    public static void Configure(HashSet<i.iZ> devices, MobileInputSources sources, TouchInputDevice? touch)
    {
        if (sources == MobileInputSources.None || (sources & ~(MobileInputSources.Touch | MobileInputSources.Gamepad | MobileInputSources.Keyboard)) != 0) throw new ArgumentOutOfRangeException(nameof(sources));
        if (!sources.HasFlag(MobileInputSources.Keyboard)) devices.RemoveWhere(device => device is l.lA);
        if (!sources.HasFlag(MobileInputSources.Gamepad)) devices.RemoveWhere(device => device is L.Lz);
        if (!sources.HasFlag(MobileInputSources.Touch)) devices.RemoveWhere(device => device is TouchInputDevice);
        else if (touch is not null) devices.Add(touch);
    }
}
