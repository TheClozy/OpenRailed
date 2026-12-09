using OpenRailed.GameAdapter;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class GraphicsQualitySelectionTests
{
    [Fact]
    public void LegacyUltraStopsRequestingDoubleResolution()
    {
        Assert.Equal(3, GraphicsQualitySelection.UpgradeLegacy(4, false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void OtherStoredEngineQualityValuesArePreserved(int quality)
    {
        Assert.Equal(quality, GraphicsQualitySelection.UpgradeLegacy(quality, false));
    }

    [Fact]
    public void DeliberatelySelectedSupersamplingSurvivesRestart()
    {
        Assert.Equal(4, GraphicsQualitySelection.UpgradeLegacy(4, true));
    }
}
