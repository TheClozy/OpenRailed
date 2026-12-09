using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;

namespace OpenRailed.Mobile;

internal sealed class TouchInputBuffer
{
    private sealed class Finger
    {
        public Vector2 Position;
        public Vector2 StartPosition;
        public bool Pressed = true;
        public bool Released;
    }

    private readonly object gate = new();
    private readonly Dictionary<int, Finger> fingers = new();
    private bool back;
    private int presses;
    private int moves;
    private int releases;
    private int cancellations;

    public void Press(int id, float x, float y)
    {
        lock (gate)
        {
            var position = Normalize(x, y);
            fingers[id] = new Finger { Position = position, StartPosition = position };
            presses++;
        }
    }

    public void Move(int id, float x, float y)
    {
        lock (gate)
        {
            moves++;
            if (fingers.TryGetValue(id, out var finger) && !finger.Released) finger.Position = Normalize(x, y);
        }
    }

    public void Release(int id, float x, float y)
    {
        lock (gate)
        {
            releases++;
            if (fingers.TryGetValue(id, out var finger))
            {
                finger.Position = Normalize(x, y);
                finger.Released = true;
            }
        }
    }

    public void Cancel()
    {
        lock (gate)
        {
            fingers.Clear();
            back = false;
            cancellations++;
        }
    }

    public void RequestBack()
    {
        lock (gate) back = true;
    }

    public bool ConsumeBack()
    {
        lock (gate)
        {
            var result = back;
            back = false;
            return result;
        }
    }

    public TouchCollection Read(int width, int height)
    {
        lock (gate)
        {
            var touches = new List<TouchLocation>(fingers.Count);
            foreach (var (id, finger) in fingers.ToArray())
            {
                var state = finger.Pressed ? TouchLocationState.Pressed : finger.Released ? TouchLocationState.Released : TouchLocationState.Moved;
                var position = finger.Pressed ? finger.StartPosition : finger.Position;
                touches.Add(new TouchLocation(id, state, position * new Vector2(width, height)));
                finger.Pressed = false;
                if (state == TouchLocationState.Released) fingers.Remove(id);
            }
            return new TouchCollection(touches.ToArray());
        }
    }

    private static Vector2 Normalize(float x, float y) => new(Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1));

    public override string ToString()
    {
        lock (gate) return $"native contacts={fingers.Count}, down={presses}, move={moves}, up={releases}, cancel={cancellations}";
    }
}
