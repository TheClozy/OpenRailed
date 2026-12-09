using Microsoft.Xna.Framework;

namespace OpenRailed.Core.Input;

public sealed class FixedSimulationClock
{
    private const double StepTicks = TimeSpan.TicksPerSecond / 60d;
    private double accumulated;
    private long steps;

    public int Advance(TimeSpan elapsed)
    {
        accumulated += Math.Clamp(elapsed.Ticks, 0, TimeSpan.TicksPerSecond / 4);
        var count = (int)Math.Floor((accumulated + 0.00001) / StepTicks);
        accumulated -= count * StepTicks;
        return count;
    }

    public GameTime NextStep()
    {
        var previous = (long)Math.Round(steps * StepTicks);
        var current = (long)Math.Round(++steps * StepTicks);
        return new GameTime(TimeSpan.FromTicks(current), TimeSpan.FromTicks(current - previous));
    }

    public void ResetGap() => accumulated = 0;
}
