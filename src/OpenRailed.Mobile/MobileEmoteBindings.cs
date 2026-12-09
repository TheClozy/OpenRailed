using i;

namespace OpenRailed.Mobile;

internal static class MobileEmoteBindings
{
    private static readonly iz.Button[] Choices = [iz.Button.Emoji1, iz.Button.Emoji2, iz.Button.Emoji3, iz.Button.Emoji4, iz.Button.Emoji5, iz.Button.Emoji6, iz.Button.Emoji7, iz.Button.Emoji8];

    public static iz.Button Buttons(int index, int page)
    {
        if (index is < 0 or > 7 || page is < 0 or > 2) throw new ArgumentOutOfRangeException();
        return Choices[index] | (page == 1 ? iz.Button.EmojiModifier : page == 2 ? iz.Button.EmojiModifier2 : iz.Button.None);
    }

    public static string Name(iZ? device, bool botCommands, int index, int page) => I.IG.A(Buttons(index, page), device!, botCommands);
}
