using OpenRailed.Networking;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class NamePolicyTests
{
    [Theory]
    [InlineData("Alex\u202EB", "AlexB")]
    [InlineData("Alex\u200FB", "AlexB")]
    [InlineData("Alex\U000E0001B", "AlexB")]
    [InlineData("Alex\u200DB", "AlexB")]
    [InlineData("{Alex}\n", "Alex")]
    [InlineData("\u202E", "Player")]
    [InlineData("                       Alex", "Alex")]
    public void NamesRejectControlAndFormattingCharacters(string value, string expected)
    {
        Assert.Equal(expected, NetworkPolicy.CleanName(value));
    }

    [Fact]
    public void NamesDoNotEndWithHalfOfAnEmoji()
    {
        Assert.Equal(new string('a', 23), NetworkPolicy.CleanName(new string('a', 23) + "\U0001F682"));
    }
}
