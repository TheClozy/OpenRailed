namespace OpenRailed.Runtime.Compatibility;

public sealed class NativeOnlineMenu : NativeLanMenu
{
    protected override bool Online => true;
}
