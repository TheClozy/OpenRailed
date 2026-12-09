using System.Text;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Microsoft.Xna.Framework;

namespace OpenRailed.Mobile;

internal static class StartupDiagnostics
{
    private static readonly object Gate = new();
    private static string? journal;
    private static bool installed;

    public static void Prepare(Context context)
    {
        var path = Path.Combine(context.FilesDir!.AbsolutePath, "startup-journal.txt");
        if (File.Exists(path))
        {
            File.Copy(path, Path.Combine(context.FilesDir.AbsolutePath, "previous-startup-journal.txt"), true);
        }
        var errorPath = Path.Combine(context.FilesDir.AbsolutePath, "last-startup-error.txt");
        if (File.Exists(errorPath))
        {
            File.Copy(errorPath, Path.Combine(context.FilesDir.AbsolutePath, "previous-startup-error.txt"), true);
            File.Delete(errorPath);
        }
        File.WriteAllText(path, $"Unrailed Android 0.6\nStarted: {DateTimeOffset.UtcNow:O}\nDevice: {Build.Manufacturer} {Build.Model}\nAndroid: {Build.VERSION.Release}, API {(int)Build.VERSION.SdkInt}\nABI: {string.Join(", ", Build.SupportedAbis ?? [])}\n");
    }

    public static void Initialize(Context context)
    {
        journal = Path.Combine(context.FilesDir!.AbsolutePath, "startup-journal.txt");
        if (installed)
        {
            return;
        }
        installed = true;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Write("Unhandled managed exception", args.ExceptionObject);
        AndroidEnvironment.UnhandledExceptionRaiser += (_, args) => Write("Unhandled Android exception", args.Exception);
        TaskScheduler.UnobservedTaskException += (_, args) => Write("Unobserved task exception", args.Exception);
        FNALoggerEXT.LogInfo = message => Write("FNA", message);
        FNALoggerEXT.LogWarn = message => Write("FNA warning", message);
        FNALoggerEXT.LogError = message => Write("FNA error", message);
    }

    public static void Write(string stage, object? detail = null)
    {
        try
        {
            lock (Gate)
            {
                if (journal is null)
                {
                    return;
                }
                using var stream = new FileStream(journal, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var writer = new StreamWriter(stream);
                writer.WriteLine($"{DateTimeOffset.UtcNow:O} [{stage}] {detail}");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            global::Android.Util.Log.Warn("Unrailed", exception.Message);
        }
    }

    public static string BuildReport(Context context)
    {
        var report = new StringBuilder();
        report.AppendLine($"Unrailed Android crash report\nDevice: {Build.Manufacturer} {Build.Model}\nAndroid: {Build.VERSION.Release}, API {(int)Build.VERSION.SdkInt}\nGenerated: {DateTimeOffset.UtcNow:O}");
        foreach (var name in new[] { "startup-journal.txt", "previous-startup-journal.txt", "last-startup-error.txt", "previous-startup-error.txt" })
        {
            var path = Path.Combine(context.FilesDir!.AbsolutePath, name);
            if (File.Exists(path))
            {
                report.AppendLine($"\n{name}");
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                var buffer = new char[65536];
                var count = reader.ReadBlock(buffer, 0, buffer.Length);
                report.Append(buffer, 0, count);
            }
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            try
            {
                using var manager = context.GetSystemService(Context.ActivityService) as ActivityManager;
                foreach (var exit in manager?.GetHistoricalProcessExitReasons(context.PackageName, 0, 4) ?? [])
                {
                    using (exit)
                    {
                        report.AppendLine($"\nAndroid process exit\nProcess: {exit.ProcessName}\nTimestamp: {exit.Timestamp}\nReason: {exit.Reason}\nStatus: {exit.Status}\nDescription: {exit.Description}\nPSS: {exit.Pss} KB, RSS: {exit.Rss} KB");
                        using var trace = exit.TraceInputStream;
                        if (trace is not null)
                        {
                            var buffer = new byte[98304];
                            var count = trace.ReadAtLeast(buffer, buffer.Length, false);
                            report.AppendLine($"Native trace base64: {Convert.ToBase64String(buffer, 0, count)}");
                            break;
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                report.AppendLine($"Android exit history unavailable: {exception}");
            }
        }
        return report.ToString();
    }
}
