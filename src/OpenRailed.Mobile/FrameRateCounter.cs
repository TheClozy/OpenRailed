namespace OpenRailed.Mobile;

internal sealed class FrameRateCounter
{
    private double start = double.NaN;
    private int frames;
    public int FramesPerSecond { get; private set; }
    public string Display { get; private set; } = "-- FPS";

    public void Record(double seconds)
    {
        if (!double.IsFinite(seconds)) return;
        if (double.IsNaN(start) || seconds < start) { start = seconds; frames = 0; return; }
        frames++;
        var elapsed = seconds - start;
        if (elapsed < 0.5) return;
        FramesPerSecond = (int)Math.Clamp(Math.Round(frames / elapsed), 0, 10000);
        Display = FramesPerSecond + " FPS";
        frames = 0;
        start = seconds;
    }

    public void Reset()
    {
        start = double.NaN;
        frames = 0;
        FramesPerSecond = 0;
        Display = "-- FPS";
    }
}
