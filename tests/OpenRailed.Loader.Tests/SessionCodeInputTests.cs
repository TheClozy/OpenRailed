using OpenRailed.Runtime.Compatibility;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class SessionCodeInputTests
{
    [Theory]
    [InlineData("47cdx", "47cd")]
    [InlineData("47cd", "47cd")]
    [InlineData("  AB12X  ", "ab12")]
    [InlineData("0000x", "0000")]
    [InlineData("123", "")]
    [InlineData("47cdq", "")]
    [InlineData("zzzzx", "")]
    [InlineData("abcdxx", "")]
    [InlineData("ab cd", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void DisplayedSessionIdsResolveToRelayRoomIds(string? value, string expected)
    {
        Assert.Equal(expected.Length > 0, SessionCodeInput.TryNormalize(value!, out var room));
        Assert.Equal(expected, room);
    }

}
