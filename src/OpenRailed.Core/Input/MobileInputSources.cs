namespace OpenRailed.Core.Input;

[Flags]
public enum MobileInputSources
{
    None = 0,
    Touch = 1,
    Gamepad = 2,
    Keyboard = 4
}

public static class MobileInputSelection
{
    public static MobileInputSources Resolve(int mode, bool touch, bool gamepad, bool keyboard) => mode switch
    {
        0 => MobileInputSources.Touch,
        1 => MobileInputSources.Gamepad,
        2 => MobileInputSources.Keyboard,
        3 => (touch ? MobileInputSources.Touch : 0) | (gamepad ? MobileInputSources.Gamepad : 0) | (keyboard ? MobileInputSources.Keyboard : 0),
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };
}
