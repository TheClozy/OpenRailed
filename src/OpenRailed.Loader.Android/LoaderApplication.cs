using global::Android.App;
using global::Android.Runtime;
using OpenRailed.Loader;

namespace OpenRailed.Mobile;

[Application(Label = "OpenRailed", Icon = "@drawable/openrailed_icon")]
public sealed class LoaderApplication(IntPtr handle, JniHandleOwnership ownership) : Application(handle, ownership)
{
    internal static string? RuntimeFailure { get; private set; }
    private FileStream? runtimeLease;

    public override void OnCreate()
    {
        base.OnCreate();
        var processName = OperatingSystem.IsAndroidVersionAtLeast(28) ? Application.ProcessName : File.ReadAllText("/proc/self/cmdline").TrimEnd('\0');
        if (processName?.EndsWith(":game", StringComparison.Ordinal) != true) return;
        var directory = GameInstallationPaths.RuntimeRoot(this);
        if (!File.Exists(Path.Combine(directory, "runtime.json"))) return;
        try
        {
            runtimeLease = GameInstallationPaths.AcquireLease(this);
            ExternalRuntimeLoader.Load(directory);
        }
        catch (Exception exception)
        {
            RuntimeFailure = exception.ToString();
            global::Android.Util.Log.Error("OpenRailedLoader", RuntimeFailure);
        }
    }
}
