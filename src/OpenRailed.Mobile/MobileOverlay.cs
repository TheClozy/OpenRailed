using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input.Touch;
using OpenRailed.Core.Input;

namespace OpenRailed.Mobile;

internal sealed class MobileOverlay
{
    private readonly string layoutPath;
    private MobileControlLayout? backup;
    private readonly HashSet<int> captured = new();
    private int dragId = -1;
    private Vector2 dragPosition;
    private int wheelId = -1;
    private bool wheelDragged;
    private Vector2 wheelDragStart;
    private int pendingChoice = -1;
    private int pendingPage;
    private int pendingSkin;
    private Viewport viewport;
    public MobileControlLayout Layout { get; }
    public ReplayOverlay Replay { get; } = new();
    public TouchCircleButton EmoteButton { get; } = new("Emote", 38);
    public TouchCircleButton PingButton { get; } = new("Ping", 44);
    public TouchCircleButton PreviousSkinButton { get; } = new("Previous skin", 30);
    public TouchCircleButton NextSkinButton { get; } = new("Next skin", 30);
    public TouchCircleButton FpsAnchor { get; } = new("FPS", 30);
    public bool TouchControlsEnabled { get; set; } = true;
    public bool ShowFps { get; set; }
    public i.iZ? EmoteDevice { get; set; }
    public bool ShowEmoteButton { get; set; }
    public bool BotCommands { get; set; }
    private string[] EditorNames => TouchControlsEnabled ? MobileControlLayout.Names : ["FPS"];
    public bool ShowSkinButtons { get; set; }
    public bool IsEditing { get; private set; }
    public string Selected { get; private set; } = "STICK";
    public bool WheelOpen { get; private set; }
    public int WheelPage { get; private set; }
    public int WheelSelection { get; private set; } = -1;
    public Rectangle EditBounds { get; private set; }
    public Rectangle CancelBounds { get; private set; }
    public Rectangle ResetBounds { get; private set; }
    public Rectangle NextBounds { get; private set; }
    public Rectangle EditorPanel { get; private set; }
    public Rectangle SizeDecrease { get; private set; }
    public Rectangle SizeIncrease { get; private set; }
    public Rectangle OpacityDecrease { get; private set; }
    public Rectangle OpacityIncrease { get; private set; }
    public Vector2 WheelCenter { get; private set; }
    public float WheelRadius { get; private set; }
    public string? SaveError { get; private set; }

    public MobileOverlay(string path, MobileTouchController controls)
    {
        layoutPath = path;
        Layout = MobileControlLayout.Load(path);
        controls.CustomizeLayout = (controller, size) => Layout.Apply(controller, EmoteButton, size, PreviousSkinButton, NextSkinButton, FpsAnchor, PingButton);
    }

    public void BeginEditing()
    {
        CloseWheel();
        PingButton.Reset();
        pendingChoice = -1;
        pendingSkin = 0;
        backup = Layout.Clone();
        IsEditing = true;
        if (!TouchControlsEnabled) Selected = "FPS";
        SaveError = null;
        dragId = -1;
    }

    public void CancelEditing()
    {
        if (backup is not null) Layout.CopyFrom(backup);
        IsEditing = false;
        backup = null;
        dragId = -1;
    }

    public void SaveEditing()
    {
        try
        {
            Layout.Save(layoutPath);
            IsEditing = false;
            backup = null;
            dragId = -1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SaveError = "Unable to save layout";
        }
    }

    public void CloseWheel()
    {
        WheelOpen = false;
        WheelSelection = -1;
        wheelId = -1;
    }

    public (int Index, int Page) ConsumeChoice()
    {
        var choice = (pendingChoice, pendingPage);
        pendingChoice = -1;
        return choice;
    }

    public int ConsumeSkinChange()
    {
        var choice = pendingSkin;
        pendingSkin = 0;
        return choice;
    }

    public TouchCollection Process(TouchCollection touches, MobileTouchController controls, Viewport size)
    {
        viewport = size;
        if (Replay.Active && !IsEditing)
        {
            CloseWheel();
            PingButton.Reset();
            pendingChoice = -1;
            pendingSkin = 0;
            Replay.TouchEnabled = TouchControlsEnabled;
            Replay.Process(touches, size);
            controls.Reset();
            return new TouchCollection();
        }
        controls.UpdateLayout(size);
        PingButton.BeginFrame();
        if (!TouchControlsEnabled || !(ShowEmoteButton || controls.ShowPauseButton)) PingButton.Reset();
        else if (PingButton.IsPressed && !touches.Any(touch => touch.Id == PingButton.ActiveTouchId && touch.State is TouchLocationState.Pressed or TouchLocationState.Moved)) PingButton.Reset();
        var scale = Math.Clamp(Math.Min(size.Width, size.Height) / 720f, 0.75f, 1.5f);
        EditBounds = new Rectangle((int)(24 * scale), (int)(18 * scale), (int)(100 * scale), (int)(42 * scale));
        CancelBounds = new Rectangle(size.Width - (int)(330 * scale), EditBounds.Y, (int)(95 * scale), EditBounds.Height);
        ResetBounds = new Rectangle(size.Width - (int)(225 * scale), EditBounds.Y, (int)(95 * scale), EditBounds.Height);
        NextBounds = new Rectangle(size.Width - (int)(120 * scale), EditBounds.Y, (int)(95 * scale), EditBounds.Height);
        var panelWidth = (int)Math.Min(size.Width * 0.45f, 420 * scale);
        EditorPanel = new Rectangle((size.Width - panelWidth) / 2, (int)(size.Height * 0.35f), panelWidth, (int)(172 * scale));
        var buttonWidth = (panelWidth - (int)(36 * scale)) / 2;
        var buttonHeight = (int)(46 * scale);
        SizeDecrease = new Rectangle(EditorPanel.X + (int)(12 * scale), EditorPanel.Y + (int)(48 * scale), buttonWidth, buttonHeight);
        SizeIncrease = new Rectangle(SizeDecrease.Right + (int)(12 * scale), SizeDecrease.Y, buttonWidth, buttonHeight);
        OpacityDecrease = new Rectangle(SizeDecrease.X, SizeDecrease.Bottom + (int)(14 * scale), buttonWidth, buttonHeight);
        OpacityIncrease = new Rectangle(SizeIncrease.X, OpacityDecrease.Y, buttonWidth, buttonHeight);
        WheelRadius = Math.Min(size.Height * 0.26f, size.Width * 0.19f);
        WheelCenter = new Vector2(Math.Clamp(EmoteButton.Center.X, WheelRadius * 1.35f, size.Width - WheelRadius * 1.35f), size.Height * 0.46f);
        var wasBlocking = IsEditing || WheelOpen;
        foreach (var touch in touches)
        {
            if (captured.Contains(touch.Id) && touch.State == TouchLocationState.Pressed) captured.Remove(touch.Id);
            if (IsEditing) HandleEditor(touch, controls);
            else if (touch.State == TouchLocationState.Pressed && EditBounds.Contains((int)touch.Position.X, (int)touch.Position.Y))
            {
                captured.Add(touch.Id);
                BeginEditing();
            }
            else if (WheelOpen) HandleWheel(touch);
            else if (TouchControlsEnabled && ShowSkinButtons && touch.State == TouchLocationState.Pressed && (PreviousSkinButton.Contains(touch.Position) || NextSkinButton.Contains(touch.Position)))
            {
                captured.Add(touch.Id);
                pendingSkin = PreviousSkinButton.Contains(touch.Position) ? -1 : 1;
            }
            else if (TouchControlsEnabled && (ShowEmoteButton || controls.ShowPauseButton) && touch.State == TouchLocationState.Pressed && EmoteButton.Contains(touch.Position))
            {
                captured.Add(touch.Id);
                WheelOpen = true;
                WheelPage = 0;
                WheelSelection = -1;
                wheelId = touch.Id;
                wheelDragged = false;
                wheelDragStart = touch.Position;
            }
            else if (TouchControlsEnabled && (ShowEmoteButton || controls.ShowPauseButton) && touch.State == TouchLocationState.Pressed && PingButton.TryPress(touch.Id, touch.Position))
            {
                captured.Add(touch.Id);
            }
        }
        if (dragId >= 0 && !touches.Any(touch => touch.Id == dragId && touch.State is TouchLocationState.Pressed or TouchLocationState.Moved)) dragId = -1;
        if (IsEditing || WheelOpen || wasBlocking)
        {
            foreach (var touch in touches) captured.Add(touch.Id);
            controls.Reset();
            PingButton.Reset();
        }
        controls.UpdateLayout(size);
        var result = new TouchCollection(touches.Where(touch => !captured.Contains(touch.Id)).ToArray());
        captured.RemoveWhere(id => !touches.Any(touch => touch.Id == id && touch.State is TouchLocationState.Pressed or TouchLocationState.Moved));
        return result;
    }

    public Vector2 Center(string name, MobileTouchController controls) => name switch
    {
        "STICK" => controls.NavigationCenter, "USE" => controls.InteractButton.Center, "DASH" => controls.DashButton.Center,
        "BACK" => controls.BackButton.Center, "PAUSE" => controls.PauseButton.Center, "PING" => PingButton.Center,
        "SKIN PREV" => PreviousSkinButton.Center, "SKIN NEXT" => NextSkinButton.Center, "FPS" => FpsAnchor.Center, _ => EmoteButton.Center
    };

    public float Radius(string name, MobileTouchController controls) => name switch
    {
        "STICK" => controls.Joystick.MaxRadius, "USE" => controls.InteractButton.Radius, "DASH" => controls.DashButton.Radius,
        "BACK" => controls.BackButton.Radius, "PAUSE" => controls.PauseButton.Radius, "PING" => PingButton.Radius,
        "SKIN PREV" => PreviousSkinButton.Radius, "SKIN NEXT" => NextSkinButton.Radius, "FPS" => FpsAnchor.Radius, _ => EmoteButton.Radius
    };

    public Vector2 WheelItemCenter(int index)
    {
        var angle = -MathF.PI / 2 + index * MathF.PI / 4;
        return WheelCenter + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * WheelRadius;
    }

    private void HandleEditor(TouchLocation touch, MobileTouchController controls)
    {
        captured.Add(touch.Id);
        if (touch.State == TouchLocationState.Pressed)
        {
            if (EditBounds.Contains((int)touch.Position.X, (int)touch.Position.Y)) { SaveEditing(); return; }
            if (CancelBounds.Contains((int)touch.Position.X, (int)touch.Position.Y)) { CancelEditing(); return; }
            if (ResetBounds.Contains((int)touch.Position.X, (int)touch.Position.Y)) { Layout.Reset(); dragId = -1; return; }
            if (NextBounds.Contains((int)touch.Position.X, (int)touch.Position.Y)) { Selected = EditorNames[(Array.IndexOf(EditorNames, Selected) + 1) % EditorNames.Length]; dragId = -1; return; }
            if (SizeDecrease.Contains((int)touch.Position.X, (int)touch.Position.Y)) { ChangeSize(false); return; }
            if (SizeIncrease.Contains((int)touch.Position.X, (int)touch.Position.Y)) { ChangeSize(true); return; }
            if (OpacityDecrease.Contains((int)touch.Position.X, (int)touch.Position.Y)) { ChangeOpacity(-0.05f); return; }
            if (OpacityIncrease.Contains((int)touch.Position.X, (int)touch.Position.Y)) { ChangeOpacity(0.05f); return; }
            if (EditorPanel.Contains((int)touch.Position.X, (int)touch.Position.Y)) return;
            foreach (var name in EditorNames.Reverse())
            {
                if (Vector2.Distance(touch.Position, Center(name, controls)) <= Math.Max(20, Radius(name, controls) * 1.15f))
                {
                    Selected = name;
                    dragId = touch.Id;
                    dragPosition = touch.Position;
                    return;
                }
            }
            dragId = touch.Id;
            dragPosition = touch.Position;
        }
        else if (touch.Id == dragId && touch.State == TouchLocationState.Moved)
        {
            {
                var position = (Center(Selected, controls) + touch.Position - dragPosition) / new Vector2(viewport.Width, viewport.Height);
                var placement = Layout[Selected];
                Layout.Set(Selected, placement with { X = position.X, Y = position.Y });
                dragPosition = touch.Position;
            }
        }
        else if (touch.Id == dragId && touch.State is TouchLocationState.Released or TouchLocationState.Invalid) dragId = -1;
    }

    public void ChangeSize(bool grow)
    {
        if (!IsEditing) return;
        var placement = Layout[Selected];
        var value = (double)placement.Scale * (grow ? 1.12 : 1 / 1.12);
        Layout.Set(Selected, placement with { Scale = (float)Math.Clamp(value, float.Epsilon, float.MaxValue) });
    }

    public void ChangeOpacity(float delta)
    {
        if (!IsEditing) return;
        var placement = Layout[Selected];
        Layout.Set(Selected, placement with { Opacity = Math.Clamp(MathF.Round((placement.Opacity + delta) * 100) / 100, 0, 1) });
    }

    private void HandleWheel(TouchLocation touch)
    {
        captured.Add(touch.Id);
        var delta = touch.Position - WheelCenter;
        var distance = delta.Length();
        if (touch.State == TouchLocationState.Pressed)
        {
            if (EmoteButton.Contains(touch.Position) || distance > WheelRadius * 1.5f) { CloseWheel(); return; }
            if (distance < WheelRadius * 0.32f) { WheelPage = (WheelPage + 1) % 3; return; }
            wheelId = touch.Id;
            wheelDragged = true;
        }
        if (touch.Id != wheelId) return;
        if (touch.State == TouchLocationState.Moved && !wheelDragged && Vector2.Distance(touch.Position, wheelDragStart) < 24) return;
        if (touch.State == TouchLocationState.Moved || touch.State == TouchLocationState.Pressed)
        {
            if (distance >= WheelRadius * 0.35f && distance <= WheelRadius * 1.5f)
            {
                var angle = MathF.Atan2(delta.Y, delta.X) + MathF.PI / 2;
                WheelSelection = ((int)MathF.Round(angle / (MathF.PI / 4)) + 8) % 8;
                wheelDragged = true;
            }
            else WheelSelection = -1;
        }
        if (touch.State == TouchLocationState.Released)
        {
            if (wheelDragged)
            {
                if (distance >= WheelRadius * 0.35f && distance <= WheelRadius * 1.5f)
                {
                    var angle = MathF.Atan2(delta.Y, delta.X) + MathF.PI / 2;
                    pendingChoice = ((int)MathF.Round(angle / (MathF.PI / 4)) + 8) % 8;
                    pendingPage = WheelPage;
                }
                CloseWheel();
            }
            wheelId = -1;
        }
        else if (touch.State == TouchLocationState.Invalid) CloseWheel();
    }
}
