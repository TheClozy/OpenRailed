namespace OpenRailed.Runtime.Compatibility;

public static class MobileGamepadInput
{
    public static int Style { get; set; }
    public static L.Lz.Type_020007A2 Profile(int index, L.Lz.Type_020007A2 fallback) => Style == 1 ? L.Lz.Type_020007A2.COm : L.Lz.Type_020007A2.CON;
}
