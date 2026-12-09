using Microsoft.Xna.Framework;

namespace OpenRailed.Core.Input;

public sealed class DynamicVirtualJoystick
{
    public bool IsActive { get; private set; }

    public int ActiveTouchId { get; private set; } = -1;

    public Vector2 Origin { get; private set; }

    public Vector2 KnobPosition { get; private set; }

    public Vector2 Direction { get; private set; }

    public float MaxRadius { get; set; } = 84f;

    public float DeadZone { get; set; } = 0.05f;

    public bool TryBegin(int touchId, Vector2 position, Rectangle activationZone)
    {
        if (IsActive || !activationZone.Contains((int)position.X, (int)position.Y))
        {
            return false;
        }

        IsActive = true;
        ActiveTouchId = touchId;
        Origin = position;
        KnobPosition = position;
        Direction = Vector2.Zero;
        return true;
    }

    public void UpdateMove(int touchId, Vector2 position)
    {
        if (!IsActive || touchId != ActiveTouchId)
        {
            return;
        }

        var delta = position - Origin;
        var length = delta.Length();

        if (length > MaxRadius && length > 0.001f)
        {
            delta = delta / length * MaxRadius;
            length = MaxRadius;
        }

        KnobPosition = Origin + delta;

        var normalizedMagnitude = MaxRadius > 0f ? length / MaxRadius : 0f;
        if (normalizedMagnitude < DeadZone || length < 0.001f)
        {
            Direction = Vector2.Zero;
            return;
        }

        var scaled = (normalizedMagnitude - DeadZone) / (1f - DeadZone);
        Direction = Vector2.Normalize(delta) * Math.Clamp(scaled, 0f, 1f);
    }

    public void End(int touchId)
    {
        if (!IsActive || touchId != ActiveTouchId)
        {
            return;
        }

        Reset();
    }

    public void Reset()
    {
        IsActive = false;
        ActiveTouchId = -1;
        Direction = Vector2.Zero;
        KnobPosition = Origin;
    }
}
