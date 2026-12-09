using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace OpenRailed.Core.Input;

public sealed class MobileTouchController
{
    private const int MousePointerId = -1000;
    private int swipeId = -1;
    private Vector2 swipePosition;

    public bool MenuMode { get; set; }
    public bool ShowPauseButton { get; set; } = true;
    public bool ShowBackButton { get; set; }
    public bool UseMouseInput { get; set; } = true;
    public Vector2 SwipeNavigation { get; private set; }
    public Vector2? JoystickCenterOverride { get; set; }
    public bool FixedJoystick { get; set; }
    public float JoystickOpacity { get; set; } = 1;
    public Action<MobileTouchController, Viewport>? CustomizeLayout { get; set; }
    public Vector2 NavigationCenter => JoystickCenterOverride ?? new Vector2(JoystickZone.Width * 0.35f, InteractButton.Center.Y);

    public DynamicVirtualJoystick Joystick { get; } = new();

    public TouchCircleButton InteractButton { get; } = new("Interact", 56f);

    public TouchCircleButton DashButton { get; } = new("Dash", 42f);
    public TouchCircleButton BackButton { get; } = new("Back", 38f);

    public TouchCircleButton PauseButton { get; } = new("||", 28f);

    public Rectangle JoystickZone { get; private set; }

    public Vector2 MoveVector { get; private set; }

    public bool IsInteractHeld => InteractButton.IsPressed;

    public bool InteractJustPressed => InteractButton.WasJustPressed;

    public bool DashJustPressed => DashButton.WasJustPressed;
    public bool BackJustPressed => BackButton.WasJustPressed;

    public bool PauseJustPressed => PauseButton.WasJustPressed;

    public Vector2? LastTapPosition { get; private set; }

    public void UpdateLayout(Viewport viewport)
    {
        var w = Math.Max(320, viewport.Width);
        var h = Math.Max(240, viewport.Height);

        var scale = Math.Clamp(Math.Min(w, h) / 720f, 0.75f, 1.5f);

        Joystick.MaxRadius = 84f * scale;
        InteractButton.Radius = 56f * scale;
        DashButton.Radius = 42f * scale;
        BackButton.Radius = 38f * scale;
        PauseButton.Radius = 28f * scale;

        var margin = 40f * scale;

        JoystickZone = new Rectangle(
            0,
            (int)(h * 0.35f),
            (int)(w * 0.50f),
            (int)(h * 0.65f));

        InteractButton.Center = new Vector2(
            w - margin - InteractButton.Radius,
            h - margin - InteractButton.Radius);

        DashButton.Center = new Vector2(
            InteractButton.Center.X - (InteractButton.Radius + DashButton.Radius + 24f * scale),
            InteractButton.Center.Y - 20f * scale);
        BackButton.Center = new Vector2(InteractButton.Center.X,
            InteractButton.Center.Y - InteractButton.Radius - BackButton.Radius - 18f * scale);

        PauseButton.Center = new Vector2(
            w * 0.5f,
            margin * 0.75f + PauseButton.Radius);
        CustomizeLayout?.Invoke(this, viewport);
        if (FixedJoystick)
        {
            var center = NavigationCenter;
            var radius = Math.Min(Joystick.MaxRadius * 1.4f, Math.Max(w, h) * 2f);
            var left = (int)Math.Max(0, center.X - radius);
            var top = (int)Math.Max(0, center.Y - radius);
            var right = (int)Math.Min(w, center.X + radius);
            var bottom = (int)Math.Min(h, center.Y + radius);
            JoystickZone = new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
        }
    }

    public void Reset()
    {
        Joystick.Reset();
        InteractButton.Reset();
        DashButton.Reset();
        BackButton.Reset();
        PauseButton.Reset();
        MoveVector = Vector2.Zero;
        LastTapPosition = null;
        swipeId = -1;
        SwipeNavigation = Vector2.Zero;
    }

    public void Update(
        TouchCollection touches,
        MouseState mouse,
        MouseState previousMouse,
        Viewport viewport,
        float dashCooldownRatio,
        bool overlayBlocking)
    {
        UpdateLayout(viewport);
        InteractButton.BeginFrame();
        DashButton.BeginFrame();
        BackButton.BeginFrame();
        PauseButton.BeginFrame();
        DashButton.CooldownRatio = Math.Clamp(dashCooldownRatio, 0f, 1f);
        LastTapPosition = null;
        SwipeNavigation = Vector2.Zero;
        if (swipeId >= 0 && (!MenuMode || !ContainsTouch(touches, swipeId))) swipeId = -1;

        ReleaseMissingTouch(InteractButton, touches);
        ReleaseMissingTouch(DashButton, touches);
        ReleaseMissingTouch(BackButton, touches);
        ReleaseMissingTouch(PauseButton, touches);
        if (!ShowPauseButton) PauseButton.Reset();
        if (!ShowBackButton) BackButton.Reset();
        if (!UseMouseInput || touches.Count > 0 || mouse.LeftButton == ButtonState.Released)
        {
            PauseButton.Release(MousePointerId);
            InteractButton.Release(MousePointerId);
            DashButton.Release(MousePointerId);
            BackButton.Release(MousePointerId);
            Joystick.End(MousePointerId);
        }
        if (Joystick.IsActive && Joystick.ActiveTouchId != MousePointerId &&
            !ContainsTouch(touches, Joystick.ActiveTouchId))
        {
            Joystick.Reset();
        }

        if (overlayBlocking)
        {
            Joystick.Reset();
            InteractButton.Reset();
            DashButton.Reset();
            BackButton.Reset();
        }

        foreach (var touch in touches)
        {
            if (touch.State == TouchLocationState.Pressed)
            {
                PauseButton.Release(touch.Id);
                InteractButton.Release(touch.Id);
                DashButton.Release(touch.Id);
                BackButton.Release(touch.Id);
                Joystick.End(touch.Id);
                LastTapPosition = touch.Position;

                if (ShowPauseButton && PauseButton.TryPress(touch.Id, touch.Position))
                {
                    continue;
                }

                if (overlayBlocking)
                {
                    continue;
                }

                if (InteractButton.TryPress(touch.Id, touch.Position))
                {
                    continue;
                }

                if (DashButton.TryPress(touch.Id, touch.Position) || ShowBackButton && BackButton.TryPress(touch.Id, touch.Position))
                {
                    continue;
                }

                if (MenuMode && !JoystickZone.Contains((int)touch.Position.X, (int)touch.Position.Y))
                {
                    if (swipeId < 0)
                    {
                        swipeId = touch.Id;
                        swipePosition = touch.Position;
                    }
                }
                else
                {
                    BeginJoystick(touch.Id, touch.Position);
                }
            }
            else if (touch.State == TouchLocationState.Moved)
            {
                if (!overlayBlocking)
                {
                    Joystick.UpdateMove(touch.Id, touch.Position);
                    if (MenuMode && touch.Id == swipeId)
                    {
                        var delta = touch.Position - swipePosition;
                        if (delta.LengthSquared() >= 24f * 24f)
                        {
                            SwipeNavigation = Math.Abs(delta.Y) >= Math.Abs(delta.X)
                                ? new Vector2(0, -Math.Sign(delta.Y)) : new Vector2(-Math.Sign(delta.X), 0);
                            swipePosition = touch.Position;
                        }
                    }
                }
            }
            else if (touch.State is TouchLocationState.Released or TouchLocationState.Invalid)
            {
                PauseButton.Release(touch.Id);
                InteractButton.Release(touch.Id);
                DashButton.Release(touch.Id);
                BackButton.Release(touch.Id);
                Joystick.End(touch.Id);
                if (swipeId == touch.Id) swipeId = -1;
            }
        }

        if (UseMouseInput && touches.Count == 0)
        {
            var mousePos = new Vector2(mouse.X, mouse.Y);
            if (mouse.LeftButton == ButtonState.Pressed && previousMouse.LeftButton == ButtonState.Released)
            {
                LastTapPosition = mousePos;

                if (!(ShowPauseButton && PauseButton.TryPress(MousePointerId, mousePos)) && !overlayBlocking)
                {
                    if (!InteractButton.TryPress(MousePointerId, mousePos) &&
                        !DashButton.TryPress(MousePointerId, mousePos) &&
                        !(ShowBackButton && BackButton.TryPress(MousePointerId, mousePos)))
                    {
                        BeginJoystick(MousePointerId, mousePos);
                    }
                }
            }
            else if (mouse.LeftButton == ButtonState.Pressed && !overlayBlocking)
            {
                Joystick.UpdateMove(MousePointerId, mousePos);
            }
            else if (mouse.LeftButton == ButtonState.Released && previousMouse.LeftButton == ButtonState.Pressed)
            {
                PauseButton.Release(MousePointerId);
                InteractButton.Release(MousePointerId);
                DashButton.Release(MousePointerId);
                BackButton.Release(MousePointerId);
                Joystick.End(MousePointerId);
            }
        }

        MoveVector = overlayBlocking
            ? Vector2.Zero
            : MapScreenStickToWorldPlane(Joystick.Direction);
    }

    private void BeginJoystick(int id, Vector2 position)
    {
        if (!JoystickZone.Contains((int)position.X, (int)position.Y)) return;
        if (FixedJoystick && Vector2.DistanceSquared(position, NavigationCenter) > MathF.Pow(Joystick.MaxRadius * 1.4f, 2)) return;
        var origin = FixedJoystick || MenuMode && Vector2.DistanceSquared(position, NavigationCenter) <= Joystick.MaxRadius * Joystick.MaxRadius * 2
            ? NavigationCenter : position;
        if (Joystick.TryBegin(id, origin, JoystickZone)) Joystick.UpdateMove(id, position);
    }

    private static void ReleaseMissingTouch(TouchCircleButton button, TouchCollection touches)
    {
        if (button.IsPressed && button.ActiveTouchId != MousePointerId &&
            !ContainsTouch(touches, button.ActiveTouchId))
        {
            button.Reset();
        }
    }

    private static bool ContainsTouch(TouchCollection touches, int id)
    {
        foreach (var touch in touches)
        {
            if (touch.Id == id && touch.State is TouchLocationState.Pressed or TouchLocationState.Moved)
            {
                return true;
            }
        }

        return false;
    }

    private static Vector2 MapScreenStickToWorldPlane(Vector2 stickDirection)
    {
        if (stickDirection.LengthSquared() < 0.0001f)
        {
            return Vector2.Zero;
        }

        return new Vector2(stickDirection.X, -stickDirection.Y);
    }
}
