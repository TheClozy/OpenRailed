using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input.Touch;

namespace OpenRailed.Mobile;

internal enum ReplayAction { Slower, TogglePlayback, Faster, NormalSpeed, Restart, Camera, ZoomOut, ZoomIn, Menu }

internal sealed class ReplayOverlay
{
    private readonly Queue<ReplayAction> actions = new();
    private readonly Dictionary<ReplayAction, Rectangle> buttons = new();
    private readonly HashSet<int> toolbarTouches = new();
    private int panId = -1;
    private Vector2 previousPan;
    private float previousPinch;
    private Vector2 pan;
    private float zoom = 1;
    public bool Active { get; private set; }
    public bool Visible { get; private set; } = true;
    public bool TouchEnabled { get; set; } = true;
    public double Speed { get; set; } = 1;
    public double Seconds { get; set; }
    public string CameraName { get; set; } = "AUTO";
    public string? Error { get; set; }
    public Rectangle Header { get; private set; }
    public Rectangle Transport { get; private set; }
    public Rectangle Toggle { get; private set; }
    public IReadOnlyDictionary<ReplayAction, Rectangle> Buttons => buttons;
    public string Time => TimeSpan.FromSeconds(Math.Clamp(Seconds, 0, 359999)).ToString(Seconds >= 3600 ? @"h\:mm\:ss" : @"mm\:ss");
    public string SpeedLabel => Speed <= 0 ? "PAUSED" : Speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x";

    public void SetActive(bool active)
    {
        if (Active == active) return;
        Active = active;
        Visible = true;
        Error = null;
        actions.Clear();
        ResetGesture();
    }

    public void ResetGesture()
    {
        panId = -1;
        previousPinch = 0;
        pan = Vector2.Zero;
        zoom = 1;
        toolbarTouches.Clear();
    }

    public void Process(TouchCollection touches, Viewport viewport)
    {
        var scale = Math.Clamp(Math.Min(viewport.Width, viewport.Height) / 720f, 0.6f, 1.5f);
        var margin = (int)(20 * scale);
        var height = (int)(48 * scale);
        Header = new Rectangle(margin, margin, viewport.Width - margin * 2, height);
        Toggle = new Rectangle(Header.Right - (int)(96 * scale), Header.Y, (int)(96 * scale), height);
        var width = Math.Min(viewport.Width - margin * 2, (int)(820 * scale));
        Transport = new Rectangle((viewport.Width - width) / 2, viewport.Height - margin - (int)(128 * scale), width, (int)(128 * scale));
        buttons.Clear();
        buttons[ReplayAction.Menu] = new Rectangle(Header.X, Header.Y, (int)(96 * scale), height);
        var gap = (int)(8 * scale);
        var slot = (Transport.Width - gap * 6) / 5;
        var transportActions = new[] { ReplayAction.Slower, ReplayAction.TogglePlayback, ReplayAction.Faster, ReplayAction.NormalSpeed, ReplayAction.Restart };
        for (var index = 0; index < transportActions.Length; index++)
            buttons[transportActions[index]] = new Rectangle(Transport.X + gap + index * (slot + gap), Transport.Bottom - height - gap, slot, height);
        var cameraWidth = Transport.Width - height * 2 - gap * 4;
        buttons[ReplayAction.Camera] = new Rectangle(Transport.X + gap, Transport.Y + gap, cameraWidth, height);
        buttons[ReplayAction.ZoomOut] = new Rectangle(buttons[ReplayAction.Camera].Right + gap, Transport.Y + gap, height, height);
        buttons[ReplayAction.ZoomIn] = new Rectangle(buttons[ReplayAction.ZoomOut].Right + gap, Transport.Y + gap, height, height);
        if (!TouchEnabled) { ResetGesture(); return; }
        foreach (var touch in touches)
        {
            if (touch.State != TouchLocationState.Pressed) continue;
            var point = new Point((int)touch.Position.X, (int)touch.Position.Y);
            if (Toggle.Contains(point)) { Visible = !Visible; toolbarTouches.Add(touch.Id); continue; }
            if (!Visible) continue;
            if (Header.Contains(point) || Transport.Contains(point))
            {
                toolbarTouches.Add(touch.Id);
                foreach (var pair in buttons) if (pair.Value.Contains(point) && actions.Count < 8) { actions.Enqueue(pair.Key); break; }
            }
        }
        var active = touches.Where(touch => touch.State is TouchLocationState.Pressed or TouchLocationState.Moved).ToArray();
        toolbarTouches.RemoveWhere(id => !active.Any(touch => touch.Id == id));
        var fingers = active.Where(touch => !toolbarTouches.Contains(touch.Id)).Take(2).ToArray();
        if (fingers.Length == 2)
        {
            var distance = Vector2.Distance(fingers[0].Position, fingers[1].Position);
            if (previousPinch > 12 && distance > 12) zoom *= Math.Clamp(previousPinch / distance, 0.5f, 2);
            previousPinch = distance;
            panId = -1;
        }
        else if (fingers.Length == 1)
        {
            if (panId == fingers[0].Id && fingers[0].State == TouchLocationState.Moved) pan += fingers[0].Position - previousPan;
            panId = fingers[0].Id;
            previousPan = fingers[0].Position;
            previousPinch = 0;
        }
        else { panId = -1; previousPinch = 0; }
    }

    public bool TryAction(out ReplayAction action) => actions.TryDequeue(out action);
    public (Vector2 Pan, float Zoom) ConsumeGesture()
    {
        var result = (pan, zoom);
        pan = Vector2.Zero;
        zoom = 1;
        return result;
    }
}
