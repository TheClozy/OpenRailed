namespace OpenRailed.GameAdapter;

public static class GraphicsQualitySelection
{
    public static int UpgradeLegacy(int quality, bool currentLabels) => !currentLabels && quality == 4 ? 3 : Math.Clamp(quality, 0, 5);
}
