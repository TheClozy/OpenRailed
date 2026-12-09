using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using OpenRailed.Core.Input;
using OpenRailed.Runtime.Compatibility;

namespace OpenRailed.Mobile;

internal sealed class AndroidOriginalGame : I.In
{
    private readonly MobileTouchController controls = new() { UseMouseInput = false, ShowPauseButton = false };
    private readonly TouchInputBuffer touchInput;
    private readonly MobileOverlay overlay;
    private readonly Action<float, float> vibrate;
    private MobileControlRenderer? controlRenderer;
    private TouchInputDevice? touchDevice;
    private i.ix? originalInput;
    private HashSet<i.iZ>? localDevices;
    private bool loaded;
    private bool firstUpdate = true;
    private bool firstDraw = true;
    private string? lastScene;
    private readonly Stopwatch performanceTimer = Stopwatch.StartNew();
    private int renderedFrames;
    private int simulationSteps;
    private bool wasForeground;
    private bool audioAttached;
    private readonly bool touchMode;
    private readonly MobileInputSources inputSources;
    private readonly MobilePlayerAppearance appearance;
    private readonly MobileReplayBridge replay = new();
    private readonly FrameRateCounter frameRate = new();
    private readonly MobileGraphicsProfile profile;
    private readonly FixedSimulationClock simulation = new();

    public AndroidOriginalGame(string gameDirectory, Action<float, float> vibrate, MobileGraphicsProfile profile, TouchInputBuffer touchInput, string layoutPath, MobileInputSources inputSources = MobileInputSources.Touch, bool showFps = false)
    {
        this.profile = profile;
        this.inputSources = inputSources;
        touchMode = inputSources.HasFlag(MobileInputSources.Touch);
        appearance = new MobilePlayerAppearance(Path.Combine(Path.GetDirectoryName(layoutPath)!, "player-appearance.json"));
        this.touchInput = touchInput;
        overlay = new MobileOverlay(layoutPath, controls);
        overlay.ShowFps = showFps;
        overlay.TouchControlsEnabled = touchMode;
        this.vibrate = vibrate;
        Content.RootDirectory = Path.Combine(gameDirectory, "Content");
        TargetElapsedTime = TimeSpan.FromSeconds(1d / profile.FramesPerSecond);
        IsFixedTimeStep = true;
        I.In.axr.IsFullScreen = true;
        I.In.axr.SupportedOrientations = DisplayOrientation.LandscapeLeft | DisplayOrientation.LandscapeRight;
        I.In.axr.PreferredBackBufferWidth = profile.Width;
        I.In.axr.PreferredBackBufferHeight = profile.Height;
        I.In.axr.PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8;
        I.In.axr.PreparingDeviceSettings += (_, args) =>
        {
            args.GraphicsDeviceInformation.PresentationParameters.MultiSampleCount = 0;
            args.GraphicsDeviceInformation.PresentationParameters.DepthStencilFormat = DepthFormat.Depth24Stencil8;
            args.GraphicsDeviceInformation.PresentationParameters.PresentationInterval = profile.VSync ? PresentInterval.One : PresentInterval.Immediate;
        };
    }

    protected override void LoadContent()
    {
        StartupDiagnostics.Write("Original LoadContent starting");
        base.LoadContent();
        profile.ApplyFrameTiming(this);
        I.In.axr.SynchronizeWithVerticalRetrace = profile.VSync;
        I.In.axr.ApplyChanges();
        global::Android.Util.Log.Info("OpenRailedFrameTiming", $"Engine limit: {profile.FramesPerSecond} FPS; target: {TargetElapsedTime.TotalMilliseconds:F3} ms; VSync: {I.In.axr.SynchronizeWithVerticalRetrace}; depth: {GraphicsDevice.PresentationParameters.DepthStencilFormat}");
        StartupDiagnostics.Write("Original LoadContent completed");
        loaded = true;
        H.HR.Property_A_E2B82E37.aQq = (_, _) => Exit();
        controlRenderer = new MobileControlRenderer(GraphicsDevice);
        var devicesField = typeof(i.ix).GetField("BaG", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException("The original input device collection is unavailable.");
        originalInput = H.HR.Property_A_E2B82E37.Property_i_6D26EBFF;
        var devices = devicesField.GetValue(originalInput) as HashSet<i.iZ>
            ?? throw new InvalidOperationException("The original input device collection could not be opened.");
        if (touchMode)
        {
            touchDevice = new TouchInputDevice(controls, vibrate, overlay);
        }
        MobileInputDevices.Configure(devices, inputSources, touchDevice);
        localDevices = devices;
        StartupDiagnostics.Write("Input sources", inputSources);
        global::Android.Util.Log.Info("OpenRailedInput", $"Enabled: {inputSources}; keyboard devices: {devices.Count(device => device is l.lA)}; gamepad slots: {devices.Count(device => device is L.Lz)}; touch devices: {devices.Count(device => device is TouchInputDevice)}");
    }

    protected override void Update(GameTime gameTime)
    {
        if (!GameLifecycle.RunFrame(() =>
        {
            if (!wasForeground)
            {
                ResetElapsedTime();
                simulation.ResetGap();
            }
            wasForeground = true;
            var count = simulation.Advance(gameTime.ElapsedGameTime);
            for (var step = 0; step < count; step++)
            {
                UpdateForeground(simulation.NextStep());
                simulationSteps++;
            }
            profile.ApplyFrameTiming(this);
        }))
        {
            wasForeground = false;
            simulation.ResetGap();
            frameRate.Reset();
            touchDevice?.e();
            overlay.CloseWheel();
            overlay.Replay.ResetGesture();
            performanceTimer.Restart();
            renderedFrames = 0;
            simulationSteps = 0;
            SuppressDraw();
        }
    }

    private void UpdateForeground(GameTime gameTime)
    {
        if (firstUpdate)
        {
            firstUpdate = false;
            StartupDiagnostics.Write("First game update");
        }
        if (!IsActive)
        {
            touchDevice?.e();
            overlay.CloseWheel();
            overlay.Replay.ResetGesture();
            performanceTimer.Restart();
            renderedFrames = 0;
            simulationSteps = 0;
            return;
        }
        var currentScene = H.HR.Property_A_E2B82E37.Property_e_C9CF5C3F.Property_a_9C526909;
        replay.Bind(currentScene, overlay.Replay);
        var menuMode = currentScene is L.LK;
        if (menuMode != controls.MenuMode)
        {
            touchDevice?.e();
            overlay.CloseWheel();
            overlay.Replay.ResetGesture();
            controls.MenuMode = menuMode;
        }
        controls.ShowPauseButton = MobileScenePolicy.ShowPause(currentScene);
        controls.ShowBackButton = MobileScenePolicy.ShowBack(currentScene);
        var parameters = GraphicsDevice.PresentationParameters;
        var viewport = new Viewport(0, 0, parameters.BackBufferWidth, parameters.BackBufferHeight);
        overlay.ShowSkinButtons = MobileScenePolicy.ShowSkins(currentScene);
        overlay.BotCommands = HasBotCommands();
        overlay.ShowEmoteButton = MobileScenePolicy.ShowEmote(currentScene, touchDevice, overlay.BotCommands);
        var input = touchInput.Read(parameters.BackBufferWidth, parameters.BackBufferHeight);
        var touches = touchMode || overlay.ShowFps || overlay.IsEditing || overlay.Replay.Active ? overlay.Process(input, controls, viewport) : new Microsoft.Xna.Framework.Input.Touch.TouchCollection();
        controls.Update(touchMode ? touches : new Microsoft.Xna.Framework.Input.Touch.TouchCollection(), default, default, viewport, 0, false);
        if (touchInput.ConsumeBack())
        {
            if (overlay.IsEditing) overlay.CancelEditing();
            else if (overlay.WheelOpen) overlay.CloseWheel();
            else if (!MobileScenePolicy.NavigateBack(currentScene, gameTime))
            {
                if (touchMode) touchDevice?.RequestBack();
                else if (currentScene is L.LK dialog && dialog.BWA) dialog.g();
                else if (controls.ShowPauseButton) I.IF.A((i.iZ?)null);
            }
        }
        if (overlay.IsEditing)
        {
            touchDevice?.e();
            return;
        }
        if (controls.BackJustPressed && MobileScenePolicy.NavigateBack(currentScene, gameTime)) controls.BackButton.Reset();
        replay.Apply(overlay.Replay, viewport);
        MobileScenePolicy.RecoverLocalMenuPlayers(currentScene, localDevices);
        base.Update(gameTime);
        var nextScene = H.HR.Property_A_E2B82E37.Property_e_C9CF5C3F.Property_a_9C526909;
        appearance.Update(nextScene);
        replay.Bind(nextScene, overlay.Replay);
        if (!audioAttached && nextScene is not N.NN and not N.Nn
            && H.HR.Property_A_E2B82E37.Property_F_09BE72A5.Property_a_9864D999 is { } audioManager)
        {
            var studio = (c.cr)typeof(h.hX).GetField("avM", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(audioManager)!;
            GameLifecycle.AttachAudio(studio.Field_04000701);
            audioAttached = true;
        }
        MobileScenePolicy.HideHelpPrompt(nextScene);
        var scene = nextScene?.GetType().FullName;
        if (scene != lastScene)
        {
            lastScene = scene;
            StartupDiagnostics.Write("Scene changed", scene);
        }
    }

    protected override void Draw(GameTime gameTime)
    {
        GameLifecycle.RunFrame(() => DrawForeground(gameTime));
    }

    private void DrawForeground(GameTime gameTime)
    {
        if (touchMode) MobileScenePolicy.HideOriginalEmojiWheel(touchDevice);
        if (firstDraw)
        {
            firstDraw = false;
            StartupDiagnostics.Write("First game draw");
        }
        replay.HideNativeHints(overlay.Replay);
        try { base.Draw(gameTime); }
        finally { replay.RestoreNativeHints(); }
        frameRate.Record((double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);
        renderedFrames++;
        if (performanceTimer.Elapsed.TotalSeconds >= 15)
        {
            StartupDiagnostics.Write("Performance", $"FPS={renderedFrames / performanceTimer.Elapsed.TotalSeconds:F1}, backbuffer={GraphicsDevice.PresentationParameters.BackBufferWidth}x{GraphicsDevice.PresentationParameters.BackBufferHeight}, samples={GraphicsDevice.PresentationParameters.MultiSampleCount}, memory={GC.GetTotalMemory(false) / 1048576} MiB, input={touchInput}, stick={controls.Joystick.IsActive}");
            global::Android.Util.Log.Info("OpenRailedFrameTiming", $"Measured rendering: {renderedFrames / performanceTimer.Elapsed.TotalSeconds:F1} FPS; simulation: {simulationSteps / performanceTimer.Elapsed.TotalSeconds:F1} steps/s; VSync: {profile.VSync}");
            if (H.HR.Property_A_E2B82E37.Property_e_C9CF5C3F.Property_a_9C526909 is L.Lt)
            {
                var worlds = H.HR.Property_A_E2B82E37.Property_ak_C41551E4;
                var menus = string.Join("; ", worlds.SelectMany(world => world.D<N.Nj>()).Select(menu => $"{menu.GetType().Name}: active={menu.Property_Bl_448CF9B1}, buttons={menu.w<P.Pf>().Count()}"));
                global::Android.Util.Log.Info("OpenRailedMenu", menus);
            }
            renderedFrames = 0;
            simulationSteps = 0;
            performanceTimer.Restart();
        }
        if (controlRenderer is null || H.HR.Property_A_E2B82E37.Property_e_C9CF5C3F.Property_a_9C526909 is N.NN or N.Nn)
        {
            return;
        }
        var drawScene = H.HR.Property_A_E2B82E37.Property_e_C9CF5C3F.Property_a_9C526909;
        controls.ShowPauseButton = MobileScenePolicy.ShowPause(drawScene);
        overlay.ShowEmoteButton = MobileScenePolicy.ShowEmote(drawScene, touchDevice, overlay.BotCommands);
        if (touchMode || overlay.ShowFps || overlay.IsEditing || overlay.Replay.Active) controlRenderer.Draw(controls, H.HR.Property_A_E2B82E37.Property_F_09BE72A5.Property_D_525A582A, overlay, frameRate.Display);
    }

    protected override void UnloadContent()
    {
        GameLifecycle.DetachAudio();
        touchDevice?.Dispose();
        touchDevice = null;
        controlRenderer?.Dispose();
        controlRenderer = null;
        LegacySdl.ClearEventWatches();
        if (originalInput is not null)
        {
            var handleField = typeof(i.ix).GetField("Bah", BindingFlags.Instance | BindingFlags.NonPublic);
            if (handleField?.GetValue(originalInput) is GCHandle { IsAllocated: true } handle)
            {
                handle.Free();
                handleField.SetValue(originalInput, default(GCHandle));
            }
            originalInput = null;
        }
        if (loaded)
        {
            loaded = false;
            base.UnloadContent();
        }
    }

    private bool HasBotCommands()
    {
        foreach (var world in H.HR.Property_A_E2B82E37.Property_ak_C41551E4)
        {
            var hasTouchPlayer = false;
            var hasBotCommand = false;
            foreach (var player in world.D<P.PK>())
            {
                if (player.Property_BG_A04EB255 == touchDevice) hasTouchPlayer = true;
                if (player.cng.Property_A_448CF9B1) hasBotCommand = true;
                if (hasTouchPlayer && hasBotCommand) return true;
            }
        }
        return false;
    }
}
