using Microsoft.Xna.Framework;

namespace OpenRailed.Core.Input;

public sealed class TouchCircleButton
{
    public Vector2 Center { get; set; }

    public float Radius { get; set; }
    public float Opacity { get; set; } = 1;

    public string Label { get; set; }

    public bool IsPressed { get; private set; }

    public bool WasJustPressed { get; private set; }

    public int ActiveTouchId { get; private set; } = -1;

    public float CooldownRatio { get; set; }

    public TouchCircleButton(string label, float radius)
    {
        Label = label;
        Radius = radius;
    }

    public bool Contains(Vector2 point)
    {
        return Vector2.DistanceSquared(point, Center) <= Radius * Radius;
    }

    public void BeginFrame()
    {
        WasJustPressed = false;
    }

    public bool TryPress(int touchId, Vector2 position)
    {
        if (IsPressed || !Contains(position))
        {
            return false;
        }

        WasJustPressed = true;

        IsPressed = true;
        ActiveTouchId = touchId;
        return true;
    }

    public void Release(int touchId)
    {
        if (IsPressed && ActiveTouchId == touchId)
        {
            IsPressed = false;
            ActiveTouchId = -1;
        }
    }

    public void Reset()
    {
        IsPressed = false;
        WasJustPressed = false;
        ActiveTouchId = -1;
    }
}
