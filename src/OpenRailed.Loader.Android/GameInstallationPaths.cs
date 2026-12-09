using OpenRailed.GameAdapter;

namespace OpenRailed.Loader;

internal static class GameInstallationPaths
{
    public static string InstallationRoot(global::Android.Content.Context context) => Path.Combine(context.GetExternalFilesDir(null)!.AbsolutePath, "Installation");
    private static bool Installed(global::Android.Content.Context context) => File.Exists(Path.Combine(InstallationRoot(context), "Runtime", "runtime.json")) && GameInstallationArchive.ContentReady(Path.Combine(InstallationRoot(context), "GameFiles"));

    public static string GameRoot(global::Android.Content.Context context)
    {
        var installed = Path.Combine(InstallationRoot(context), "GameFiles");
        return Installed(context) ? installed : Path.Combine(context.GetExternalFilesDir(null)!.AbsolutePath, "GameFiles");
    }

    public static string RuntimeRoot(global::Android.Content.Context context)
    {
        var installed = Path.Combine(InstallationRoot(context), "Runtime");
        return Installed(context) ? installed : Path.Combine(context.GetExternalFilesDir(null)!.AbsolutePath, "Runtime");
    }

    public static FileStream AcquireLease(global::Android.Content.Context context) => new(Path.Combine(context.NoBackupFilesDir!.AbsolutePath, "game-session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
}
