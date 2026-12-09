using System.Globalization;
using System.Reflection;

namespace OpenRailed.Mobile;

internal sealed record MobileGraphicsProfile(string Name, int Width, int Height, int FramesPerSecond, int Quality, bool? Shadows = null, bool VSync = false)
{
    public static MobileGraphicsProfile Custom(int width, int height, int fps, int quality, bool? shadows = null, bool vsync = false)
    {
        if (width is < 240 or > 7680 || height is < 240 or > 4320) throw new ArgumentOutOfRangeException(nameof(width), "Resolution must be between 240 × 240 and 7680 × 4320.");
        if (fps is < 15 or > 1000) throw new ArgumentOutOfRangeException(nameof(fps), "FPS must be between 15 and 1000.");
        if (quality is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(quality));
        return new("Custom", width / 2 * 2, height / 2 * 2, fps, quality, shadows, vsync);
    }

    public static MobileGraphicsProfile Create(int preset, int displayWidth, int displayHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(displayWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(displayHeight);
        var (name, maximumWidth, maximumHeight, fps, quality) = preset switch
        {
            1 => ("Performance", 960, 540, 30, 5),
            2 => ("Quality", 1600, 900, 30, 0),
            3 => ("Smooth", 1280, 720, 60, 5),
            _ => ("Balanced", 1280, 720, 30, 5)
        };
        var landscapeWidth = Math.Max(displayWidth, displayHeight);
        var landscapeHeight = Math.Min(displayWidth, displayHeight);
        var scale = Math.Min(1d, Math.Min((double)maximumWidth / landscapeWidth, (double)maximumHeight / landscapeHeight));
        var width = Math.Max(2, (int)(landscapeWidth * scale) / 2 * 2);
        var height = Math.Max(2, (int)(landscapeHeight * scale) / 2 * 2);
        return new MobileGraphicsProfile(name, width, height, fps, quality);
    }

    public void Apply(string saveDirectory)
    {
        Directory.CreateDirectory(saveDirectory);
        var path = Path.Combine(saveDirectory, "settings.txt");
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(path))
        {
            foreach (var line in File.ReadLines(path))
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
                var delimiter = line.IndexOf('\t');
                if (delimiter < 0) delimiter = line.IndexOf(' ');
                if (delimiter > 0) settings[line[..delimiter].ToLowerInvariant()] = line[(delimiter + 1)..];
            }
        }
        settings["resolutionwidth"] = Width.ToString(CultureInfo.InvariantCulture);
        settings["resolutionheight"] = Height.ToString(CultureInfo.InvariantCulture);
        settings["windowmode"] = "2";
        settings["quality"] = Quality.ToString(CultureInfo.InvariantCulture);
        settings["shadows"] = (Shadows ?? Quality != 5).ToString();
        settings["optinuploadquestionv3"] = "True";
        settings["enabletelemetry"] = "False";
        settings["anonymizeleaderboard"] = "True";
        var temporary = path + ".mobile.tmp";
        File.WriteAllLines(temporary, settings.Select(pair => $"{pair.Key}\t{pair.Value}"));
        File.Move(temporary, path, true);
    }

    public void ConfigureOriginalDisplay()
    {
        var display = typeof(I.In).GetField("axS", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingFieldException("The original display size is unavailable.");
        display.SetValue(null, new K.KF { BGo = Width, BGP = Height });
    }

    public void ApplyFrameTiming(Microsoft.Xna.Framework.Game game)
    {
        var interval = TimeSpan.FromSeconds(1d / FramesPerSecond);
        if (game.TargetElapsedTime != interval) game.TargetElapsedTime = interval;
        if (!game.IsFixedTimeStep) game.IsFixedTimeStep = true;
    }
}
