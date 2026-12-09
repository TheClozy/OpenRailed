using global::Android.App;
using global::Android.Content;
using global::Android.Content.PM;
using global::Android.OS;
using global::Android.Views;
using global::Android.Widget;
using Org.Libsdl.App;
using OpenRailed.Runtime.Compatibility;
using Environment = System.Environment;
using OpenRailed.Core.Input;

namespace OpenRailed.Mobile;

[Activity(Label = "OpenRailed", ScreenOrientation = ScreenOrientation.SensorLandscape, LaunchMode = LaunchMode.SingleTask,
    Process = ":game",
    Theme = "@android:style/Theme.NoTitleBar.Fullscreen",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.ScreenLayout)]
public sealed class GameActivity : SDLActivity
{
    internal const string ContentDirectoryExtra = "unrailed.content_directory";
    internal const string GraphicsPresetExtra = "unrailed.graphics_preset";
    internal const string CustomWidthExtra = "openrailed.custom_width";
    internal const string CustomHeightExtra = "openrailed.custom_height";
    internal const string CustomFpsExtra = "openrailed.custom_fps";
    internal const string CustomQualityExtra = "openrailed.custom_quality";
    internal const string NativeResolutionExtra = "openrailed.native_resolution";
    internal const string TouchModeExtra = "openrailed.touch_mode";
    internal const string InputSourcesExtra = "openrailed.input_sources";
    internal const string GamepadStyleExtra = "openrailed.gamepad_style";
    internal const string PlayerNameExtra = "openrailed.player_name";
    internal const string ShowFpsExtra = "openrailed.show_fps";
    internal const string VSyncExtra = "openrailed.vsync";
    internal const string RelayEndpointExtra = "openrailed.relay_endpoint";
    internal const string GraphicsBackendExtra = "openrailed.graphics_backend";
    private MobileGraphicsProfile profile = null!;
    private string graphicsDriver = "OpenGL";
    private string gameDirectory = string.Empty;
    private bool audioInitialized;
    private long lastHaptic;
    private readonly TouchInputBuffer touchInput = new();
    private SDLSurface? inputSurface;
    private readonly int[] surfacePosition = new int[2];
    private bool inputGeometryLogged;
    private bool resumed;
    private bool focused;
    private AudioLifecycleThread? audioThread;
    private global::Android.Net.Wifi.WifiManager.MulticastLock? discoveryLock;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        StartupDiagnostics.Initialize(this);
        audioThread = new AudioLifecycleThread();
        GameLifecycle.Enable(audioThread.Invoke);
        StartupDiagnostics.Write("Game activity created");
        gameDirectory = Intent?.GetStringExtra(ContentDirectoryExtra) ?? string.Empty;
        var backend = Intent?.GetIntExtra(GraphicsBackendExtra, 0) ?? 0;
        graphicsDriver = backend switch
        {
            1 => "OpenGL",
            2 => "Vulkan",
            _ => string.Equals(Build.Model, "X400", StringComparison.OrdinalIgnoreCase) ? "Vulkan" : "OpenGL"
        };
        var metrics = Resources!.DisplayMetrics!;
        var preset = Intent?.GetIntExtra(GraphicsPresetExtra, 0) ?? 0;
        var displayWidth = Math.Max(metrics.WidthPixels, metrics.HeightPixels);
        var displayHeight = Math.Min(metrics.WidthPixels, metrics.HeightPixels);
        if (GetDisplayMode() is { } mode)
        {
            displayWidth = Math.Max(mode.PhysicalWidth, mode.PhysicalHeight);
            displayHeight = Math.Min(mode.PhysicalWidth, mode.PhysicalHeight);
        }
        var native = Intent?.GetBooleanExtra(NativeResolutionExtra, false) == true;
        profile = preset == 4
            ? MobileGraphicsProfile.Custom(native ? displayWidth : Intent!.GetIntExtra(CustomWidthExtra, 1280), native ? displayHeight : Intent!.GetIntExtra(CustomHeightExtra, 720), Intent!.GetIntExtra(CustomFpsExtra, 30), Intent.GetIntExtra(CustomQualityExtra, 5))
            : MobileGraphicsProfile.Create(preset, displayWidth, displayHeight);
        profile = profile with { VSync = Intent?.GetBooleanExtra(VSyncExtra, false) == true };
        global::Android.Util.Log.Info("OpenRailedDisplay", $"{profile.Name}: {profile.Width}x{profile.Height}, {profile.FramesPerSecond} FPS, quality {profile.Quality}, shadows {profile.Shadows ?? profile.Quality != 5}");
        if (!ContentInstallation.IsReady(gameDirectory))
        {
            base.OnCreate(savedInstanceState);
            Finish();
            return;
        }
        Environment.SetEnvironmentVariable("FNA_GAMEPAD_NUM_GAMEPADS", "8");
        Environment.SetEnvironmentVariable("FNA_KEYBOARD_USE_SCANCODES", "1");
        Environment.SetEnvironmentVariable("SDL_TOUCH_MOUSE_EVENTS", "0");
        Environment.SetEnvironmentVariable("SDL_MOUSE_TOUCH_EVENTS", "0");
        Environment.SetEnvironmentVariable("FNA3D_FORCE_DRIVER", graphicsDriver);
        Environment.SetEnvironmentVariable("FNA3D_OPENGL_FORCE_ES3", "1");
        StartupDiagnostics.Write("SDL initialization starting", graphicsDriver);
        base.OnCreate(savedInstanceState);
        StartupDiagnostics.Write("SDL activity initialized");
        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        ConfigureDisplayRefresh();
    }

    private global::Android.Views.Display.Mode? GetDisplayMode()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30)) return Display?.GetMode();
#pragma warning disable CA1422
        return WindowManager?.DefaultDisplay?.GetMode();
#pragma warning restore CA1422
    }

    private global::Android.Views.Display.Mode[]? GetSupportedDisplayModes()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30)) return Display?.GetSupportedModes()?.ToArray();
#pragma warning disable CA1422
        return WindowManager?.DefaultDisplay?.GetSupportedModes()?.ToArray();
#pragma warning restore CA1422
    }

    private void ConfigureDisplayRefresh()
    {
        if (Window is not { } window || GetDisplayMode() is not { } current) return;
        var modes = GetSupportedDisplayModes()?.Where(mode => mode.PhysicalWidth == current.PhysicalWidth && mode.PhysicalHeight == current.PhysicalHeight).OrderBy(mode => mode.RefreshRate).ToArray();
        if (modes is not { Length: > 0 } || window.Attributes is not { } attributes) return;
        var selected = modes.FirstOrDefault(mode => mode.RefreshRate + 0.5f >= profile.FramesPerSecond) ?? modes[^1];
        attributes.PreferredDisplayModeId = selected.ModeId;
        attributes.PreferredRefreshRate = selected.RefreshRate;
        window.Attributes = attributes;
        global::Android.Util.Log.Info("OpenRailedFrameTiming", $"Requested display mode: {selected.RefreshRate:F1} Hz; render limit: {profile.FramesPerSecond} FPS");
    }

    protected override string[] GetLibraries() => ["SDL3", "FNA3D", "FAudio", "fmod", "fmodstudio"];

    protected override SDLSurface CreateSDLSurface(Context context)
    {
        inputSurface = base.CreateSDLSurface(context);
        return inputSurface;
    }

    public override bool DispatchTouchEvent(MotionEvent? motion)
    {
        if (motion is not null)
        {
            var surface = inputSurface is { Width: > 0, Height: > 0 } ? inputSurface : Window?.DecorView;
            var width = Math.Max(1, surface?.Width ?? 1);
            var height = Math.Max(1, surface?.Height ?? 1);
            surface?.GetLocationOnScreen(surfacePosition);
            var offsetX = motion.RawX - motion.GetX(0) - surfacePosition[0];
            var offsetY = motion.RawY - motion.GetY(0) - surfacePosition[1];
            float X(int pointer) => (motion.GetX(pointer) + offsetX) / width;
            float Y(int pointer) => (motion.GetY(pointer) + offsetY) / height;
            if (!inputGeometryLogged && motion.ActionMasked == MotionEventActions.Down)
            {
                inputGeometryLogged = true;
                StartupDiagnostics.Write("Native input surface", $"{width}x{height}, offset={surfacePosition[0]},{surfacePosition[1]}");
            }
            var index = motion.ActionIndex;
            switch (motion.ActionMasked)
            {
                case MotionEventActions.Down:
                    touchInput.Cancel();
                    touchInput.Press(motion.GetPointerId(index), X(index), Y(index));
                    break;
                case MotionEventActions.PointerDown:
                    touchInput.Press(motion.GetPointerId(index), X(index), Y(index));
                    break;
                case MotionEventActions.Move:
                    for (var pointer = 0; pointer < motion.PointerCount; pointer++)
                        touchInput.Move(motion.GetPointerId(pointer), X(pointer), Y(pointer));
                    break;
                case MotionEventActions.Up:
                case MotionEventActions.PointerUp:
                    touchInput.Release(motion.GetPointerId(index), X(index), Y(index));
                    break;
                case MotionEventActions.Cancel:
                case MotionEventActions.Outside:
                    touchInput.Cancel();
                    break;
            }
        }
        return base.DispatchTouchEvent(motion);
    }

    public override void OnBackPressed()
    {
        touchInput.Cancel();
        touchInput.RequestBack();
    }

    public override bool DispatchKeyEvent(KeyEvent? keyEvent)
    {
        if (keyEvent?.KeyCode == Keycode.Back)
        {
            if (keyEvent.Action == KeyEventActions.Up) OnBackPressed();
            return true;
        }
        return base.DispatchKeyEvent(keyEvent);
    }

    protected override void OnPause()
    {
        resumed = false;
        GameLifecycle.SetForeground(false);
        touchInput.Cancel();
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        ConfigureDisplayRefresh();
        resumed = true;
        GameLifecycle.SetForeground(focused);
        LanGameNetwork.SetForeground(true);
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        focused = hasFocus;
        GameLifecycle.SetForeground(resumed && focused);
        if (!hasFocus) touchInput.Cancel();
        base.OnWindowFocusChanged(hasFocus);
    }

    protected override void OnStop()
    {
        GameLifecycle.SetForeground(false);
        LanGameNetwork.SetForeground(false);
        base.OnStop();
    }

    public override void LoadLibraries()
    {
        StartupDiagnostics.Write("Native library loading starting");
        try
        {
            base.LoadLibraries();
            StartupDiagnostics.Write("Native libraries loaded");
        }
        catch (Exception exception)
        {
            StartupDiagnostics.Write("Native library loading failed", exception);
            throw;
        }
    }

    protected override void Main()
    {
        string? previousDirectory = null;
        try
        {
            StartupDiagnostics.Write("Game thread entered");
            SDL3.SDL.SDL_SetHintWithPriority("FNA3D_FORCE_DRIVER", graphicsDriver, SDL3.SDL.SDL_HintPriority.SDL_HINT_OVERRIDE);
            SDL3.SDL.SDL_SetHintWithPriority("FNA3D_OPENGL_FORCE_ES3", "1", SDL3.SDL.SDL_HintPriority.SDL_HINT_OVERRIDE);
            SDL3.SDL.SDL_SetHintWithPriority("SDL_TOUCH_MOUSE_EVENTS", "0", SDL3.SDL.SDL_HintPriority.SDL_HINT_OVERRIDE);
            SDL3.SDL.SDL_SetHintWithPriority("SDL_MOUSE_TOUCH_EVENTS", "0", SDL3.SDL.SDL_HintPriority.SDL_HINT_OVERRIDE);
            StartupDiagnostics.Write("FMOD initialization starting");
            FmodBootstrap.Initialize(this);
            LanGameNetwork.LocalPlayerName = PlayerIdentity.Normalize(Intent?.GetStringExtra(PlayerNameExtra));
            OnlineGameNetwork.Endpoint = Intent?.GetStringExtra(RelayEndpointExtra) ?? "";
            global::Android.Util.Log.Info("OpenRailedProfile", $"Player name configured; show FPS: {Intent?.GetBooleanExtra(ShowFpsExtra, false) == true}");
            LanGameNetwork.DiscoveryStateChanged = enabled => RunOnUiThread(() =>
            {
                if (enabled && resumed)
                {
                    var wifi = (global::Android.Net.Wifi.WifiManager?)ApplicationContext!.GetSystemService(WifiService);
                    discoveryLock ??= wifi?.CreateMulticastLock("OpenRailed.LAN");
                    if (discoveryLock is { IsHeld: false }) discoveryLock.Acquire();
                }
                else if (discoveryLock is { IsHeld: true }) discoveryLock.Release();
            });
            audioInitialized = true;
            StartupDiagnostics.Write("FMOD initialized");
            previousDirectory = Directory.GetCurrentDirectory();
            Directory.SetCurrentDirectory(gameDirectory);
            PortableContent.Configure(gameDirectory);
            var saves = Path.Combine(FilesDir!.AbsolutePath, "GameState");
            profile.Apply(saves);
            StartupDiagnostics.Write("Mobile graphics profile", profile);
            using var text = new AndroidTextRenderer(Path.Combine(gameDirectory, "Content"));
            StartupDiagnostics.Write("Fonts initialized");
            I.In.axh = new LocalGameStorage(saves, text.Render, OpenUrl);
            MobileGamepadInput.Style = Math.Clamp(Intent?.GetIntExtra(GamepadStyleExtra, 0) ?? 0, 0, 1);
            I.In.axI = new k.kz();
            I.In.axK = new k.kZ();
            I.In.Property_A_B3DA6F08 = new L.LQ();
            profile.ConfigureOriginalDisplay();
            StartupDiagnostics.Write("Original game constructor starting");
            var sources = (MobileInputSources)(Intent?.GetIntExtra(InputSourcesExtra, 1) ?? 1);
            if (sources == MobileInputSources.None || (sources & ~(MobileInputSources.Touch | MobileInputSources.Gamepad | MobileInputSources.Keyboard)) != 0) throw new InvalidOperationException("Select at least one input source in the launcher.");
            using var game = new AndroidOriginalGame(gameDirectory, Vibrate, profile, touchInput, Path.Combine(saves, "mobile-controls.json"), sources, Intent?.GetBooleanExtra(ShowFpsExtra, false) == true);
            StartupDiagnostics.Write("Original game constructor completed");
            game.Run();
            StartupDiagnostics.Write("Game loop ended normally");
            RunOnUiThread(Finish);
        }
        catch (Exception exception)
        {
            StartupDiagnostics.Write("Game startup failed", exception);
            File.WriteAllText(Path.Combine(FilesDir!.AbsolutePath, "last-startup-error.txt"), exception.ToString());
            RunOnUiThread(Finish);
        }
        finally
        {
            GameLifecycle.DetachAudio();
            LegacySdl.ClearEventWatches();
            if (previousDirectory is not null)
            {
                Directory.SetCurrentDirectory(previousDirectory);
            }
        }
    }

    private void Vibrate(float left, float right)
    {
        var now = SystemClock.UptimeMillis();
        if (Math.Max(left, right) < 0.2f || now - lastHaptic < 100)
        {
            return;
        }
        lastHaptic = now;
        RunOnUiThread(() => Window?.DecorView.PerformHapticFeedback(FeedbackConstants.ContextClick));
    }

    private void OpenUrl(string address) => RunOnUiThread(() =>
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && (uri.Host.Equals("discord.gg", StringComparison.OrdinalIgnoreCase)
                || uri.Host.Equals("discord.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.Equals("discordapp.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".discord.com", StringComparison.OrdinalIgnoreCase))) return;
        try
        {
            using var intent = new Intent(Intent.ActionView, global::Android.Net.Uri.Parse(address));
            StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
            Toast.MakeText(this, "No application can open this link.", ToastLength.Long)?.Show();
        }
    });

    protected override void OnDestroy()
    {
        StartupDiagnostics.Write("Game activity destroying");
        GameLifecycle.SetForeground(false);
        base.OnDestroy();
        GameLifecycle.DetachAudio();
        audioThread?.Dispose();
        audioThread = null;
        if (audioInitialized)
        {
            FmodBootstrap.Close();
            audioInitialized = false;
        }
        StartupDiagnostics.Write("Game process ending");
        Java.Lang.JavaSystem.Exit(0);
    }
}
