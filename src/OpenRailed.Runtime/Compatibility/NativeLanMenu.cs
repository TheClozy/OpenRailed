using System;
using System.Collections.Generic;
using H;
using I;
using L;
using O;
using N;
using P;
using j;
using h;
using Microsoft.Xna.Framework;

namespace OpenRailed.Runtime.Compatibility;

public class NativeLanMenu : OJ
{
    private readonly List<Pf> lobbyButtons = new();
    private LanGameNetwork network;
    private LanLobby[] visible = Array.Empty<LanLobby>();
    private Pf status;
    private int page;
    private int ticks;
    private static WeakReference<NativeLanMenu> active;
    private readonly Dictionary<Pf, string> labels = new();

    protected virtual bool Online => false;
    public static OJ OnlineOrLan() => In.Property_B_1C477E12 is LanGameNetwork { IsOnline: false } ? new NativeLanMenu() : new NativeOnlineMenu();
    public static Nj JoinOrLan(string code) => In.Property_B_1C477E12 is LanGameNetwork { IsOnline: false } ? new NativeLanMenu() : new NativeOnlineMenu();
    public static Pf ModeButton(Nj owner) => Button("LAN", (context, player) => owner.A(context, new NativeLanMenu()));

    public static bool HandleHostLoss()
    {
        if (In.Property_B_1C477E12 is not LanGameNetwork network || network.A()) return false;
        network.a();
        var scenes = HR.Property_A_E2B82E37.Property_e_C9CF5C3F;
        scenes.f();
        scenes.A(new Lt(network.IsOnline ? new NativeOnlineMenu() : new NativeLanMenu(), true));
        IG.Method_06002A35(HU.a(HU.Type_02000482.ConnectionLost), network.IsOnline ? "The online host disconnected." : "The LAN host disconnected.", null);
        return true;
    }

    public static void UseLocal()
    {
        if (In.Property_B_1C477E12 is not LanGameNetwork lan) return;
        lan.D();
        In.Property_A_B3DA6F08 = new LQ();
    }

    public override void ac()
    {
        active = new WeakReference<NativeLanMenu>(this);
        if (In.Property_B_1C477E12 is LanGameNetwork existing && existing.IsOnline == Online) network = existing;
        else
        {
            if (In.Property_B_1C477E12 is LanGameNetwork previous) previous.D();
            network = Online ? new OnlineGameNetwork(LanGameNetwork.LocalPlayerName) : new LanGameNetwork(LanGameNetwork.LocalPlayerName);
            In.Property_A_B3DA6F08 = network;
        }
        A("Network");
        var actions = new Lu();
        var create = Button(Online ? "Create online game" : "Create LAN game", (context, player) => { if (network.ConnectionReady) A(context, new OH(network.d(), true)); });
        actions.A(create);
        if (Online) actions.A(Button("Join by session ID", JoinByCode));
        actions.A(Button(Online ? "Refresh connection" : "Refresh lobbies", (context, player) => { network.Refresh(); Refresh(); }));
        if (!Online) actions.A(Button("Next page", (context, player) => { page++; Refresh(); }));
        status = Button(Online ? "Connecting to online server…" : "Searching your Wi-Fi…", null);
        status.Property_D_26DD2B39 = false;
        if (Online) actions.A(status);
        actions.A(this);
        if (!Online)
        {
            var list = new Lu { Property_A_3C571AB1 = new Vector3(10, 0, 0) };
            list.A(status);
            for (var index = 0; index < 4; index++)
            {
                var slot = index;
                var button = Button("No lobby", (context, player) => Join(context, slot));
                lobbyButtons.Add(button);
                list.A(button);
            }
            list.A(this);
        }
        Method_06003716((context, player) => { UseLocal(); A(context, new OO()); });
        Method_06003715(false);
        network.Refresh();
        Refresh();
    }

    private static Pf Button(string text, Action<Io, PK> action) => new(HU.Type_02000482.None, text, action, hL.Type_020004CC.BrM);

    internal static void Poll(LanGameNetwork owner)
    {
        if (active != null && active.TryGetTarget(out var menu) && menu.network == owner && ++menu.ticks % 30 == 0) menu.Refresh();
    }

    private void SetLabel(Pf button, string text)
    {
        if (labels.TryGetValue(button, out var previous) && previous == text) return;
        labels[button] = text;
        button.Method_0600245B(HU.Type_02000482.None, text);
    }

    private void Refresh()
    {
        if (Online)
        {
            SetLabel(status, !string.IsNullOrEmpty(network.LastError) ? network.LastError : network.ConnectionReady ? "Online server ready" : "Connecting to online server…");
            return;
        }
        var all = network.Lobbies;
        var pages = Math.Max(1, (all.Length + 3) / 4);
        page %= pages;
        var count = Math.Min(4, Math.Max(0, all.Length - page * 4));
        visible = new LanLobby[count];
        Array.Copy(all, page * 4, visible, 0, count);
        var message = !string.IsNullOrEmpty(network.LastError) ? network.LastError : !network.ConnectionReady ? "Connecting to online server…" : all.Length == 0 ? (Online ? "No online games found\nCreate a lobby to play" : "No LAN games found\nUse the same Wi-Fi") : $"{(Online ? "Online" : "LAN")} games · {page + 1}/{pages}";
        SetLabel(status, message);
        for (var index = 0; index < lobbyButtons.Count; index++)
        {
            var button = lobbyButtons[index];
            var available = index < visible.Length;
            var lobby = available ? visible[index] : null;
            button.Property_D_26DD2B39 = available && lobby.Open && lobby.Players < lobby.Capacity;
            var name = lobby?.Name.Replace("{", "").Replace("}", "").Replace("\n", " ") ?? "";
            SetLabel(button, available ? $"{name}\n{lobby.Players}/{lobby.Capacity}" : "No lobby");
        }
    }

    private void Join(Io context, int slot)
    {
        if (slot >= visible.Length) return;
        network.SelectedLobby = visible[slot];
        A(context, new OH(visible[slot].Id + "x", false));
    }

    private void JoinByCode(Io context, PK player)
    {
        network.SelectedLobby = null;
        A(context, new Oi(""));
    }
}
