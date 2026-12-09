using global::Android.App;
using global::Android.Content;
using global::Android.OS;
using global::Android.Widget;
using OpenRailed.Loader;
using OpenRailed.GameAdapter;

namespace OpenRailed.Mobile;

[Activity(Label = "OpenRailed", MainLauncher = true, Exported = true, Theme = "@android:style/Theme.Material.NoActionBar",
    ScreenOrientation = global::Android.Content.PM.ScreenOrientation.SensorLandscape,
    ConfigurationChanges = global::Android.Content.PM.ConfigChanges.Orientation | global::Android.Content.PM.ConfigChanges.ScreenSize | global::Android.Content.PM.ConfigChanges.KeyboardHidden)]
public sealed partial class LoaderLauncherActivity : Activity
{
    private const int RuntimeRequest = 401;
    private const int ContentRequest = 402;
    private const int InstallationRequest = 403;
    private TextView status = null!;
    private Button play = null!;
    private bool importing;
    private static int importInProgress;
    private static readonly HttpClient RelayHttp = new();
    private CancellationTokenSource? installationCancellation;
    private CancellationTokenSource? relayCancellation;
    private string GameDirectory => GameInstallationPaths.GameRoot(this);
    private string RuntimeDirectory => GameInstallationPaths.RuntimeRoot(this);

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        StartupDiagnostics.Prepare(this);
        StartupDiagnostics.Initialize(this);
        var qualityPreferences = GetPreferences(FileCreationMode.Private)!;
        if (!qualityPreferences.GetBoolean("quality_labels_v2", false))
            qualityPreferences.Edit()!.PutInt("custom_quality", GraphicsQualitySelection.UpgradeLegacy(qualityPreferences.GetInt("custom_quality", 5), false))!.PutBoolean("quality_labels_v2", true)!.Apply();
        InitializeLauncher();
    }

    private void InitializeLauncher()
    {
        BuildLauncher();
        RefreshStatus();
        if (GetPreferences(FileCreationMode.Private)!.GetBoolean("check_updates", true)) _ = CheckForUpdates();
        _ = RefreshAutoRelayAsync(probe: true);
        var suggestedServer = Intent?.GetStringExtra("openrailed.online_server");
        Intent?.RemoveExtra("openrailed.online_server");
        if (suggestedServer is { Length: > 0 } && OnlineEndpointPolicy.IsValid(suggestedServer))
        {
            new AlertDialog.Builder(this)!.SetTitle("Configure online server")!
                .SetMessage($"Use this server for OpenRailed online games?\n\n{suggestedServer}")!
                .SetPositiveButton("Use server", (_, _) =>
                {
                    GetPreferences(FileCreationMode.Private)!.Edit()!.PutString("relay_endpoint", suggestedServer)!.PutInt("relay_mode", 1)!.Apply();
                    Recreate();
                })!
                .SetNegativeButton("Cancel", (_, _) => { })!.Show();
        }
        var testImport = Intent?.GetBooleanExtra("openrailed.import_installation", false) == true;
        Intent?.RemoveExtra("openrailed.import_installation");
        if (testImport)
        {
            var testPath = Path.Combine(GetExternalFilesDir(null)!.AbsolutePath, "Installation.Test.zip");
            using var testIntent = new Intent();
            testIntent.SetData(global::Android.Net.Uri.FromFile(new Java.IO.File(testPath)));
            OnActivityResult(InstallationRequest, Result.Ok, testIntent);
        }
        else if (Intent?.GetBooleanExtra("openrailed.start_game", false) == true && play.Enabled) StartGame();
        ShowLastStartupErrorIfPresent();
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (play is not null) ShowLastStartupErrorIfPresent();
    }

    private void ShowLastStartupErrorIfPresent()
    {
        var path = Path.Combine(FilesDir!.AbsolutePath, "last-startup-error.txt");
        if (!File.Exists(path)) return;
        string details;
        try
        {
            details = File.ReadAllText(path);
            File.Delete(path);
        }
        catch (IOException)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(details)) return;
        var text = Label(details, 13);
        text.SetPadding(Dp(20), Dp(12), Dp(20), Dp(16));
        text.SetTextIsSelectable(true);
        var scroll = new ScrollView(this);
        scroll.AddView(text);
        new AlertDialog.Builder(this)!.SetTitle("Previous game launch failed")!
            .SetView(scroll)!
            .SetNeutralButton("Copy error", (_, _) =>
            {
                if (GetSystemService(ClipboardService) is global::Android.Content.ClipboardManager clipboard)
                {
                    clipboard.PrimaryClip = ClipData.NewPlainText("OpenRailed startup error", details);
                    Toast.MakeText(this, "Error copied to clipboard.", ToastLength.Short)?.Show();
                }
            })!
            .SetPositiveButton("Close", (_, _) => { })!.Show();
    }

    private void RefreshStatus(bool preserveStatusText = false)
    {
        var ready = ContentInstallation.IsReady(GameDirectory);
        var runtime = false;
        string? runtimeError = null;
        if (File.Exists(Path.Combine(RuntimeDirectory, "runtime.json")))
        {
            try
            {
                ExternalRuntimePackage.Validate(RuntimeDirectory);
                runtime = true;
            }
            catch (Exception exception)
            {
                runtimeError = exception.Message;
            }
        }
        if (!preserveStatusText)
            status.Text = runtimeError ?? (runtime && ready ? "Game data: ready" : runtime || ready ? "Game data: incomplete. Import the full installation ZIP." : "Game data: not imported");
        play.Enabled = runtime && ready && !importing && LoaderApplication.RuntimeFailure is null;
    }

    private void StartGame()
    {
        try
        {
            if (Volatile.Read(ref importInProgress) != 0) throw new InvalidOperationException("Wait for the game import to finish before starting the game.");
            ExternalRuntimePackage.Validate(RuntimeDirectory);
            using var intent = new Intent(this, typeof(GameActivity));
            intent.PutExtra(GameActivity.ContentDirectoryExtra, GameDirectory);
            var preferences = GetPreferences(FileCreationMode.Private)!;
            var mode = Math.Clamp(preferences.GetInt("input_mode", preferences.GetBoolean("touch_mode", true) ? 0 : 1), 0, 3);
            var sources = OpenRailed.Core.Input.MobileInputSelection.Resolve(mode, preferences.GetBoolean("multi_touch", true), preferences.GetBoolean("multi_gamepad", true), preferences.GetBoolean("multi_keyboard", true));
            if (sources == OpenRailed.Core.Input.MobileInputSources.None) throw new InvalidOperationException("Select at least one input source in Controls.");
            intent.PutExtra(GameActivity.GraphicsPresetExtra, 4);
            intent.PutExtra(GameActivity.InputSourcesExtra, (int)sources);
            intent.PutExtra(GameActivity.GamepadStyleExtra, preferences.GetInt("gamepad_style", 0));
            intent.PutExtra(GameActivity.PlayerNameExtra, OpenRailed.Core.Input.PlayerIdentity.Normalize(preferences.GetString("player_name", "Player")));
            intent.PutExtra(GameActivity.ShowFpsExtra, preferences.GetBoolean("show_fps", false));
            intent.PutExtra(GameActivity.VSyncExtra, preferences.GetBoolean("vsync", false));
            intent.PutExtra(GameActivity.RelayEndpointExtra, ResolveRelayEndpoint(preferences));
            intent.PutExtra(GameActivity.CustomWidthExtra, preferences.GetInt("custom_width", 1280));
            intent.PutExtra(GameActivity.CustomHeightExtra, preferences.GetInt("custom_height", 720));
            intent.PutExtra(GameActivity.CustomFpsExtra, preferences.GetInt("custom_fps", 60));
            intent.PutExtra(GameActivity.CustomQualityExtra, preferences.GetInt("custom_quality", 5));
            intent.PutExtra(GameActivity.GraphicsBackendExtra, Math.Clamp(preferences.GetInt("graphics_backend", 0), 0, 2));
            intent.PutExtra(GameActivity.NativeResolutionExtra, preferences.GetBoolean("custom_native", false));
            StartActivity(intent);
        }
        catch (Exception exception)
        {
            status.Text = exception.ToString();
            global::Android.Util.Log.Error("OpenRailedLoader", exception.ToString());
        }
    }

    protected override async void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (resultCode == Result.Ok && data?.Data is { } saveUri && requestCode is SaveImportRequest or SaveExportRequest)
        {
            await TransferSaves(requestCode, saveUri);
            return;
        }
        if (resultCode != Result.Ok || data?.Data is not { } source || importing || requestCode is not RuntimeRequest and not ContentRequest and not InstallationRequest) return;
        if (Interlocked.CompareExchange(ref importInProgress, 1, 0) != 0)
        {
            status.Text = "A game import is already running.";
            return;
        }
        importing = true;
        Window?.AddFlags(global::Android.Views.WindowManagerFlags.KeepScreenOn);
        play.Enabled = false;
        installationCancellation = new CancellationTokenSource();
        var cancellation = installationCancellation.Token;
        ShowImportProgress();
        var succeeded = false;
        string? finalImportMessage = null;
        var temporary = Path.Combine(CacheDir!.AbsolutePath, "game-import.zip");
        var memory = new ActivityManager.MemoryInfo();
        (GetSystemService(ActivityService) as ActivityManager)?.GetMemoryInfo(memory);
        var parallelCompilation = System.Environment.ProcessorCount >= 4 && memory.TotalMem >= 6L * 1024 * 1024 * 1024 && memory.AvailMem >= 4L * 1024 * 1024 * 1024;
        try
        {
            await Task.Yield();
            using var lease = GameInstallationPaths.AcquireLease(this);
            if (requestCode == RuntimeRequest && ExternalRuntimeLoader.Loaded) throw new InvalidOperationException("Close and restart the app before replacing the loaded game code.");
            using (var input = ContentResolver!.OpenInputStream(source) ?? throw new IOException("The selected file cannot be opened."))
            using (var output = File.Create(temporary))
            {
                var buffer = new byte[81920];
                var statFs = new global::Android.OS.StatFs(CacheDir.AbsolutePath);
                long nextSpaceCheck = 0;
                long copied = 0;
                int count;
                while ((count = await input.ReadAsync(buffer, cancellation)) > 0)
                {
                    if ((copied += count) > 2147483648) throw new InvalidDataException("The installation ZIP exceeds the 2 GB limit.");
                    if (copied >= nextSpaceCheck)
                    {
                        statFs.Restat(CacheDir.AbsolutePath);
                        if (statFs.AvailableBytes < count + 134217728L) throw new IOException("Not enough free storage to copy the ZIP. Free at least 128 MB of additional space and retry.");
                        nextSpaceCheck = copied + 16L * 1024 * 1024;
                    }
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellation);
                }
            }
            SetImportProgress("Validating the selected game files…");
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker = new Thread(() =>
            {
                try
                {
                    void Progress(string message)
                    {
                        global::Android.Util.Log.Info("OpenRailedImport", message);
                        RunOnUiThread(() => SetImportProgress(cancellation.IsCancellationRequested ? "Cancelling safely…" : message));
                    }
                    if (requestCode == InstallationRequest)
                    {
                        Progress("Preparing installation tools…");
                        var references = CompilerReferenceCache.Prepare(this, cancellation);
                        GameInstallationArchive.Import(temporary, references, GameInstallationPaths.InstallationRoot(this), Progress, path => new global::Android.OS.StatFs(path).AvailableBytes, cancellation, parallelCompilation);
                    }
                    else if (requestCode == RuntimeRequest) ExternalRuntimePackage.Import(temporary, RuntimeDirectory);
                    else ContentInstallation.Import(temporary, GameDirectory, (_, _) => { }, cancellation);
                    GC.Collect();
                    completion.SetResult();
                }
                catch (Exception exception)
                {
                    completion.SetException(exception);
                }
            }, 8 * 1024 * 1024) { IsBackground = true, Name = "OpenRailed installation" };
            worker.Start();
            await completion.Task;
            succeeded = true;
        }
        catch (System.OperationCanceledException)
        {
            finalImportMessage = "Import cancelled. The previous installation is unchanged.";
            status.Text = finalImportMessage;
        }
        catch (Exception exception)
        {
            finalImportMessage = exception.Message;
            status.Text = finalImportMessage;
            global::Android.Util.Log.Error("OpenRailedImport", exception.ToString());
        }
        finally
        {
            importing = false;
            CloseImportProgress(succeeded, finalImportMessage);
            Interlocked.Exchange(ref importInProgress, 0);
            Window?.ClearFlags(global::Android.Views.WindowManagerFlags.KeepScreenOn);
            installationCancellation.Dispose();
            installationCancellation = null;
            if (File.Exists(temporary)) File.Delete(temporary);
            RefreshStatus(preserveStatusText: !succeeded);
            if (succeeded && Intent?.GetBooleanExtra("openrailed.start_after_import", false) == true) StartGame();
        }
    }

    protected override void OnDestroy()
    {
        installationCancellation?.Cancel();
        startupCancellation?.Cancel();
        updateCancellation?.Cancel();
        relayCancellation?.Cancel();
        relayCancellation?.Dispose();
        relayCancellation = null;
        base.OnDestroy();
    }

    private static int GetRelayMode(ISharedPreferences preferences) =>
        Math.Clamp(preferences.GetInt("relay_mode", string.IsNullOrWhiteSpace(preferences.GetString("relay_endpoint", "")) ? 0 : 1), 0, 1);

    private static string ResolveRelayEndpoint(ISharedPreferences preferences) =>
        GetRelayMode(preferences) == 1
            ? (preferences.GetString("relay_endpoint", "") ?? "").Trim()
            : (preferences.GetString("auto_relay_endpoint", "") ?? "").Trim();

    private void SetOnlineServerStatus(string message, bool? ready = null)
    {
        if (IsFinishing || IsDestroyed || onlineServerStatus is null) return;
        onlineServerStatus.Text = message;
        onlineServerStatus.SetTextColor(ready switch
        {
            true => ReadyColor,
            false => AlertColor,
            _ => MutedColor
        });
    }

    private async Task RefreshAutoRelayAsync(bool probe)
    {
        if (IsFinishing || IsDestroyed) return;
        relayCancellation?.Cancel();
        relayCancellation?.Dispose();
        var cancellation = relayCancellation = new CancellationTokenSource();
        var preferences = GetPreferences(FileCreationMode.Private)!;
        var mode = GetRelayMode(preferences);
        var cached = preferences.GetString("auto_relay_endpoint", "") ?? "";
        if (mode == 0) SetOnlineServerStatus("Checking automatic online server…");
        try
        {
            var discovery = await OnlineRelayDirectory.DiscoverAsync(RelayHttp, cached, cancellation.Token);
            if (IsFinishing || IsDestroyed) return;
            if (discovery.Endpoint is { Length: > 0 })
                preferences.Edit()!.PutString("auto_relay_endpoint", discovery.Endpoint)!.Apply();
            if (GetRelayMode(preferences) != 0) return;
            if (!discovery.Ready || discovery.Endpoint is null)
            {
                SetOnlineServerStatus(discovery.Message, false);
                return;
            }
            if (!probe)
            {
                SetOnlineServerStatus(discovery.Message, true);
                return;
            }
            SetOnlineServerStatus("Waking up automatic online server…");
            var health = await OnlineRelayDirectory.WarmUpAndProbeAsync(RelayHttp, discovery.Endpoint, cancellation.Token);
            if (IsFinishing || IsDestroyed || GetRelayMode(preferences) != 0) return;
            SetOnlineServerStatus(health.Message, health.Reachable);
        }
        catch (System.OperationCanceledException) { }
    }

    private async Task TestRelayEndpointAsync(string endpoint)
    {
        if (IsFinishing || IsDestroyed) return;
        if (string.IsNullOrWhiteSpace(endpoint) || !OnlineEndpointPolicy.IsValid(endpoint))
        {
            SetOnlineServerStatus("Enter a valid wss:// server address first.", false);
            return;
        }
        relayCancellation?.Cancel();
        relayCancellation?.Dispose();
        var cancellation = relayCancellation = new CancellationTokenSource();
        SetOnlineServerStatus("Testing connection and waking server…");
        try
        {
            var result = await OnlineRelayDirectory.WarmUpAndProbeAsync(RelayHttp, endpoint, cancellation.Token);
            if (IsFinishing || IsDestroyed) return;
            SetOnlineServerStatus(result.Message, result.Reachable);
        }
        catch (System.OperationCanceledException) { }
    }
}
