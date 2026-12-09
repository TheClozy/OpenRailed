using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using OpenRailed.Core.Input;

namespace OpenRailed.Mobile;

internal sealed record ControlPlacement(float X, float Y, float Scale = 1, float Opacity = 1);

internal sealed class MobileControlLayout
{
    public static readonly string[] Names = ["STICK", "USE", "DASH", "BACK", "PAUSE", "EMOTE", "PING", "SKIN PREV", "SKIN NEXT", "FPS"];
    private readonly Dictionary<string, ControlPlacement> entries = new(StringComparer.Ordinal);

    public MobileControlLayout() => Reset();
    public ControlPlacement this[string name] => entries[name];

    public void Reset()
    {
        entries.Clear();
        entries["STICK"] = new(0.135f, 0.72f, 1, 0.85f);
        entries["USE"] = new(0.885f, 0.78f);
        entries["DASH"] = new(0.765f, 0.82f, 1, 0.95f);
        entries["BACK"] = new(0.885f, 0.56f, 1, 0.95f);
        entries["PAUSE"] = new(0.94f, 0.09f, 1, 0.9f);
        entries["EMOTE"] = new(0.785f, 0.62f, 1, 0.9f);
        entries["PING"] = new(0.68f, 0.62f, 1, 0.9f);
        entries["SKIN PREV"] = new(0.075f, 0.18f, 1, 0.95f);
        entries["SKIN NEXT"] = new(0.175f, 0.18f, 1, 0.95f);
        entries["FPS"] = new(0.84f, 0.09f, 1, 0.85f);
    }

    public void Set(string name, ControlPlacement placement)
    {
        if (!entries.ContainsKey(name) || !float.IsFinite(placement.X) || !float.IsFinite(placement.Y)
            || !float.IsFinite(placement.Scale) || placement.Scale <= 0 || !float.IsFinite(placement.Opacity)) return;
        entries[name] = placement with
        {
            X = Math.Clamp(placement.X, 0, 1), Y = Math.Clamp(placement.Y, 0, 1),
            Opacity = Math.Clamp(placement.Opacity, 0, 1)
        };
    }

    public MobileControlLayout Clone()
    {
        var clone = new MobileControlLayout();
        foreach (var name in Names) clone.Set(name, this[name]);
        return clone;
    }

    public void CopyFrom(MobileControlLayout other)
    {
        foreach (var name in Names) Set(name, other[name]);
    }

    public static MobileControlLayout Load(string path)
    {
        var layout = new MobileControlLayout();
        try
        {
            if (File.Exists(path))
            {
                var values = JsonSerializer.Deserialize<Dictionary<string, ControlPlacement>>(File.ReadAllText(path));
                foreach (var pair in values ?? [])
                    if (pair.Value is not null) layout.Set(pair.Key == "DROP" ? "BACK" : pair.Key, pair.Value);
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException) { }
        return layout;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(entries));
        File.Move(temporary, path, true);
    }

    public void Apply(MobileTouchController controls, TouchCircleButton emote, Viewport viewport, TouchCircleButton? previousSkin = null, TouchCircleButton? nextSkin = null, TouchCircleButton? fps = null, TouchCircleButton? ping = null)
    {
        var scale = Math.Clamp(Math.Min(viewport.Width, viewport.Height) / 720f, 0.75f, 1.5f);
        void ApplyButton(string name, TouchCircleButton button, float radius)
        {
            var placement = this[name];
            button.Radius = (float)Math.Min((double)radius * scale * placement.Scale, float.MaxValue / 16d);
            button.Center = Position(placement, button.Radius, viewport);
            button.Opacity = placement.Opacity;
        }
        ApplyButton("USE", controls.InteractButton, 68);
        ApplyButton("DASH", controls.DashButton, 54);
        ApplyButton("BACK", controls.BackButton, 46);
        ApplyButton("PAUSE", controls.PauseButton, 36);
        ApplyButton("EMOTE", emote, 48);
        if (ping is not null) ApplyButton("PING", ping, 44);
        if (previousSkin is not null) ApplyButton("SKIN PREV", previousSkin, 38);
        if (nextSkin is not null) ApplyButton("SKIN NEXT", nextSkin, 38);
        if (fps is not null) ApplyButton("FPS", fps, 34);
        var stick = this["STICK"];
        controls.Joystick.MaxRadius = (float)Math.Min(104d * scale * stick.Scale, float.MaxValue / 16d);
        controls.JoystickCenterOverride = Position(stick, controls.Joystick.MaxRadius, viewport);
        controls.JoystickOpacity = stick.Opacity;
        controls.FixedJoystick = true;
    }

    private static Vector2 Position(ControlPlacement placement, float radius, Viewport viewport) => new(
        placement.X * viewport.Width, placement.Y * viewport.Height);
}
