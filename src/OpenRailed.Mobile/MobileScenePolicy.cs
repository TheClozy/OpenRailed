using System.Reflection;

namespace OpenRailed.Mobile;

internal static class MobileScenePolicy
{
    private static readonly FieldInfo? TutorialHelp = typeof(L.Lx).GetField("bAu", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? EmojiOffset = typeof(M.Mx).GetField("Cfo", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? DialogContent = typeof(L.LK).GetField("BWd", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly PropertyInfo? TextFieldEditing = typeof(P.Pe).GetProperty("Property_aV_448CF9B1", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    public static bool ShowPause(I.Ii? scene) => scene is L.Lv or L.Lx or L.LX or L.LV;

    public static bool ShowEmote(I.Ii? scene, i.iZ? touchDevice, bool botCommands)
    {
        if (scene is null or L.LK or N.NN or N.Nn) return false;
        if (ShowPause(scene) || botCommands) return true;
        if (touchDevice is null) return false;
        foreach (var world in H.HR.Property_A_E2B82E37.Property_ak_C41551E4)
            foreach (var player in world.D<P.PK>())
                if (player.Property_BG_A04EB255 == touchDevice && player.Property_BK_448CF9B1 && player.cNQ is not null)
                    return true;
        return false;
    }

    public static void RecoverLocalMenuPlayers(I.Ii? scene, IReadOnlyCollection<i.iZ>? devices)
    {
        if (scene is not L.Lt || devices is null
            || I.In.Property_B_1C477E12 is not OpenRailed.Runtime.Compatibility.LanGameNetwork network
            || network.K() is not null || network.b() != i.il.aZF) return;
        foreach (var world in H.HR.Property_A_E2B82E37.Property_ak_C41551E4)
            foreach (var player in world.D<P.PK>())
                if (player.Property_BG_A04EB255 is { } device && devices.Contains(device) && !player.Property_BK_448CF9B1)
                    player.Property_BJ_CA5B091A.A(-1, player);
    }

    public static bool IsEditingText(I.Ii? scene)
    {
        if (scene is not L.Lt) return false;
        var worlds = H.HR.Property_A_E2B82E37?.Property_ak_C41551E4;
        if (worlds is null) return false;
        foreach (var world in worlds)
            foreach (var menu in world.D<N.Nj>())
                if (menu.Property_Bl_448CF9B1 && menu.w<P.Pe>().Any(field => TextFieldEditing?.GetValue(field) is true))
                    return true;
        return false;
    }

    public static bool ShowBack(I.Ii? scene) => scene is L.LK dialog ? dialog.BWA || HasBackHandler(dialog) : IsEditingText(scene) || (scene is L.Lt && FindBack() is not null);

    private static bool HasBackHandler(L.LK dialog)
    {
        if (DialogContent?.GetValue(dialog) is not I.If root) return false;
        var pending = new Queue<I.If>();
        pending.Enqueue(root);
        var visited = new HashSet<I.If>();
        while (pending.TryDequeue(out var element) && visited.Count < 512)
        {
            if (!visited.Add(element)) continue;
            if (element is m.ms { CKb: not null }) return true;
            if (element is M.Mz wrapper && wrapper.Property_b_0B73E2B6 is { } child) pending.Enqueue(child);
            if (element is L.LJ list && list.Property_b_9102117A is { } children)
                foreach (var item in children) if (item is not null) pending.Enqueue(item);
        }
        return false;
    }

    public static bool ShowSkins(I.Ii? scene) => scene is L.Lt && H.HR.Property_A_E2B82E37.Property_ak_C41551E4.Any(world => world.D<N.Nj>().Any(menu => menu.Property_Bl_448CF9B1 && menu.Property_aC_448CF9B1));

    private static (j.jh World, P.Pf Button)? FindBack()
    {
        var worlds = H.HR.Property_A_E2B82E37?.Property_ak_C41551E4;
        if (worlds is null) return null;
        foreach (var world in worlds.AsEnumerable().Reverse())
        {
            if (!world.D<P.PK>().Any(player => player.Property_BK_448CF9B1)) continue;
            foreach (var menu in world.D<N.Nj>())
            {
                if (!menu.Property_Bl_448CF9B1 || menu is O.Op) continue;
                foreach (var button in menu.w<P.Pf>())
                    if (button.Property_au_8E3E7BDA == h.hL.Type_020004CC.Brm && button.Property_aW_448CF9B1 && button.Property_aw_998B6A9C is not null) return (world, button);
            }
        }
        return null;
    }

    public static bool NavigateBack(I.Ii? scene, Microsoft.Xna.Framework.GameTime time)
    {
        if (scene is L.LV replay) { MobileReplayBridge.OpenMenu(replay); return true; }
        if (IsEditingText(scene)) return false;
        if (scene is not L.Lt || FindBack() is not { } target) return false;
        var world = target.World.c<N.NV>();
        var player = target.World.D<P.PK>().FirstOrDefault(item => item.Property_BK_448CF9B1);
        if (world is null || player is null) return false;
        target.Button.Property_aw_998B6A9C(new I.Io { axW = world, axw = time, axX = time }, player);
        return true;
    }

    public static void HideOriginalEmojiWheel(i.iZ? onlyDevice = null)
    {
        foreach (var world in H.HR.Property_A_E2B82E37.Property_ak_C41551E4)
            foreach (var player in world.D<P.PK>())
                if ((onlyDevice is null || player.Property_BG_A04EB255 == onlyDevice) && player.cNQ is not null) EmojiOffset?.SetValue(player.cNQ, new Microsoft.Xna.Framework.Vector2(100000, 100000));
    }

    public static void HideHelpPrompt(I.Ii? scene)
    {
        if (scene is L.Lx && TutorialHelp?.GetValue(scene) is j.jF prompt)
        {
            prompt.Method_0600441F(false);
            TutorialHelp.SetValue(scene, null);
        }
    }
}
