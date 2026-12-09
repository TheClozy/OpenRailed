using global::Android.Content;
using global::Android.Graphics;
using global::Android.Graphics.Drawables;
using global::Android.Views;
using global::Android.Widget;
using OpenRailed.Loader;
using Path = System.IO.Path;

namespace OpenRailed.Mobile;

public sealed partial class LoaderLauncherActivity
{
    private static readonly Color BackgroundColor = Color.Rgb(19, 23, 28);
    private static readonly Color SidebarColor = Color.Rgb(25, 30, 36);
    private static readonly Color CardColor = Color.Rgb(32, 38, 46);
    private static readonly Color CardInnerColor = Color.Rgb(22, 27, 33);
    private static readonly Color LineColor = Color.Rgb(50, 58, 69);
    private static readonly Color AccentColor = Color.Rgb(240, 168, 56);
    private static readonly Color ReadyColor = Color.Rgb(76, 175, 112);
    private static readonly Color AlertColor = Color.Rgb(224, 86, 70);
    private static readonly Color TextColor = Color.Rgb(244, 241, 234);
    private static readonly Color MutedColor = Color.Rgb(152, 164, 178);
    private readonly Dictionary<string, LinearLayout> pages = new();
    private readonly Dictionary<string, Button> tabs = new();
    private LinearLayout body = null!;
    private ScrollView pageScroll = null!;
    private int profileSlot;
    private TextView profileStatus = null!;
    private LinearLayout updateBanner = null!;
    private TextView updateBannerText = null!;
    private Button updateBannerDownload = null!;
    private Button updateHeaderButton = null!;
    private TextView homeUpdateStatus = null!;
    private TextView launchSummary = null!;
    private TextView? onlineServerStatus;

    private const float LauncherScale = 0.72f;

    private int Dp(float value) => (int)(value * LauncherScale * Resources!.DisplayMetrics!.Density + 0.5f);

    private Drawable Surface(Color color, bool border = true) =>
        LauncherTheme.RoundedBox(color, border ? LineColor : null, Dp(10), border ? Math.Max(1, Dp(1)) : 0);

    private LinearLayout Column() => new(this) { Orientation = Orientation.Vertical };

    private TextView Label(string text, float size = 16, bool heading = false)
    {
        var view = new TextView(this) { Text = text, TextSize = size * LauncherScale };
        view.SetTextColor(heading ? TextColor : MutedColor);
        if (heading) view.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        view.SetPadding(0, Dp(3), 0, Dp(6));
        return view;
    }

    private Button ActionButton(string title, Action action, Color? fill = null)
    {
        var button = new Button(this)
        {
            Text = title,
            TextSize = 14.5f * LauncherScale,
            Background = LauncherTheme.RoundedBox(fill ?? Color.Rgb(43, 51, 61), fill.HasValue ? null : LineColor, Dp(8), fill.HasValue ? 0 : Math.Max(1, Dp(1)))
        };
        button.SetAllCaps(false);
        button.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        button.SetTextColor(fill.HasValue ? Color.Rgb(18, 22, 27) : TextColor);
        button.SetPadding(Dp(14), Dp(4), Dp(14), Dp(4));
        button.StateListAnimator = null;
        button.Click += (_, _) => action();
        button.LayoutParameters = new LinearLayout.LayoutParams(-1, Dp(44)) { BottomMargin = Dp(8) };
        return button;
    }

    private LinearLayout Card(string title)
    {
        var card = Column();
        card.Background = Surface(CardColor);
        card.SetPadding(Dp(18), Dp(14), Dp(18), Dp(16));
        var heading = Label(title, 18, true);
        heading.SetTextColor(TextColor);
        card.AddView(heading);
        return card;
    }

    private void StyleChoice(Button button, bool selected)
    {
        button.Background = LauncherTheme.RoundedBox(
            selected ? Color.Rgb(48, 43, 33) : CardInnerColor,
            selected ? AccentColor : LineColor,
            Dp(8),
            Math.Max(1, Dp(1)));
        button.SetTextColor(selected ? AccentColor : TextColor);
    }

    private void ImportZip(int request)
    {
        if (importing) return;
        using var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/zip");
        StartActivityForResult(intent, request);
    }

    private void BuildLauncher()
    {
        Window?.SetStatusBarColor(BackgroundColor);
        Window?.SetNavigationBarColor(BackgroundColor);
        Window?.AddFlags(WindowManagerFlags.Fullscreen);

        var root = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        root.SetBackgroundColor(BackgroundColor);

        var sidebar = Column();
        sidebar.SetBackgroundColor(SidebarColor);
        sidebar.SetPadding(Dp(14), Dp(16), Dp(14), Dp(14));

        var brandRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        brandRow.SetGravity(GravityFlags.Center);
        brandRow.SetPadding(Dp(4), 0, Dp(4), Dp(16));

        var brandIcon = new ImageView(this);
        brandIcon.SetImageResource(Resources!.GetIdentifier("openrailed_icon", "drawable", PackageName));
        brandIcon.SetScaleType(ImageView.ScaleType.CenterCrop);
        brandIcon.Background = Surface(CardInnerColor);
        brandIcon.ClipToOutline = true;
        brandRow.AddView(brandIcon, new LinearLayout.LayoutParams(Dp(56), Dp(56)));
        sidebar.AddView(brandRow);

        var tabItems = new (string Key, string Title)[]
        {
            ("Game", "Play"),
            ("Controls", "Controls"),
            ("Settings", "Settings"),
            ("Updates", "Updates"),
            ("About", "About")
        };
        foreach (var item in tabItems)
        {
            var button = ActionButton(item.Title, () => SelectPage(item.Key));
            button.Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
            button.SetPadding(Dp(16), Dp(4), Dp(12), Dp(4));
            button.LayoutParameters = new LinearLayout.LayoutParams(-1, Dp(42)) { BottomMargin = Dp(6) };
            sidebar.AddView(button);
            tabs.Add(item.Key, button);
        }

        var spacer = new View(this);
        sidebar.AddView(spacer, new LinearLayout.LayoutParams(-1, 0, 1));

        updateHeaderButton = ActionButton("Update available", () => SelectPage("Updates"), AlertColor);
        updateHeaderButton.LayoutParameters = new LinearLayout.LayoutParams(-1, Dp(38)) { BottomMargin = Dp(8) };
        updateHeaderButton.Visibility = ViewStates.Gone;
        sidebar.AddView(updateHeaderButton);

        var githubRow = new LinearLayout(this) { Orientation = Orientation.Horizontal, Background = Surface(CardColor) };
        githubRow.SetGravity(GravityFlags.CenterVertical);
        githubRow.SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
        var githubIcon = new ImageView(this) { ContentDescription = "OpenRailed on GitHub" };
        githubIcon.SetImageResource(Resources!.GetIdentifier("github_mark", "drawable", PackageName));
        githubRow.AddView(githubIcon, new LinearLayout.LayoutParams(Dp(18), Dp(18)) { RightMargin = Dp(8) });
        var githubLabel = Label("GitHub", 13.5f, true);
        githubLabel.SetPadding(0, 0, 0, 0);
        githubRow.AddView(githubLabel);
        githubRow.Click += (_, _) => StartActivity(new Intent(Intent.ActionView, global::Android.Net.Uri.Parse("https://github.com/TheClozy/OpenRailed")));
        sidebar.AddView(githubRow, new LinearLayout.LayoutParams(-1, Dp(40)));

        root.AddView(sidebar, new LinearLayout.LayoutParams(Dp(192), -1));

        var railDivider = new View(this);
        railDivider.SetBackgroundColor(LineColor);
        root.AddView(railDivider, new LinearLayout.LayoutParams(Math.Max(1, Dp(1)), -1));

        body = Column();
        body.SetPadding(Dp(24), Dp(20), Dp(24), Dp(24));
        pageScroll = new ScrollView(this) { FillViewport = true };
        pageScroll.AddView(body);
        root.AddView(pageScroll, new LinearLayout.LayoutParams(0, -1, 1));

        SetContentView(root);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            if (Window?.InsetsController is { } controller)
            {
                controller.Hide(WindowInsets.Type.StatusBars() | WindowInsets.Type.NavigationBars());
                controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
            }
        }
        else
        {
#pragma warning disable CA1422
            if (Window is { } window) window.DecorView.SystemUiVisibility = (StatusBarVisibility)(SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation | SystemUiFlags.ImmersiveSticky);
#pragma warning restore CA1422
        }
        BuildGamePage();
        BuildControlsPage();
        BuildSettingsPage();
        BuildAboutPage();
        BuildUpdatesPage();
        RefreshLaunchSummary();
        var initial = Intent?.GetStringExtra("openrailed.launcher_tab") ?? "Game";
        SelectPage(pages.ContainsKey(initial) ? initial : "Game");
    }

    private void SelectPage(string name)
    {
        body.RemoveAllViews();
        foreach (var pair in tabs)
        {
            var active = pair.Key == name;
            pair.Value.SetTextColor(active ? AccentColor : MutedColor);
            pair.Value.Background = active
                ? LauncherTheme.ActiveTabDrawable(Color.Rgb(38, 45, 55), AccentColor, Dp(8), Math.Max(3, Dp(4)))
                : LauncherTheme.RoundedBox(Color.Transparent, null, Dp(8), 0);
        }
        body.AddView(pages[name]);
        pageScroll.Post(() => pageScroll.ScrollTo(0, 0));
    }

    private void BuildGamePage()
    {
        var page = Column();
        pages.Add("Game", page);

        updateBanner = new LinearLayout(this) { Orientation = Orientation.Horizontal, Visibility = ViewStates.Gone };
        updateBanner.SetGravity(GravityFlags.CenterVertical);
        updateBanner.Background = LauncherTheme.RoundedBox(Color.Rgb(46, 30, 31), AlertColor, Dp(10), Math.Max(1, Dp(1)));
        updateBanner.SetPadding(Dp(16), Dp(10), Dp(16), Dp(10));
        updateBanner.LayoutParameters = new LinearLayout.LayoutParams(-1, -2) { BottomMargin = Dp(14) };
        updateBannerText = Label("Update available", 14, true);
        updateBannerText.SetTextColor(TextColor);
        updateBannerText.SetPadding(0, 0, Dp(12), 0);
        updateBanner.AddView(updateBannerText, new LinearLayout.LayoutParams(0, -2, 1));
        updateBannerDownload = ActionButton("Download APK", () => { if (latestRelease?.Download is { } uri) OpenUpdateLink(uri); }, ReadyColor);
        updateBannerDownload.LayoutParameters = new LinearLayout.LayoutParams(Dp(140), Dp(38)) { RightMargin = Dp(8) };
        updateBannerDownload.Visibility = ViewStates.Gone;
        updateBanner.AddView(updateBannerDownload);
        var bannerDetails = ActionButton("Details", () => SelectPage("Updates"));
        bannerDetails.LayoutParameters = new LinearLayout.LayoutParams(Dp(100), Dp(38));
        updateBanner.AddView(bannerDetails);
        page.AddView(updateBanner);

        var hero = new LinearLayout(this) { Orientation = Orientation.Horizontal, Background = Surface(CardColor) };
        hero.SetGravity(GravityFlags.CenterVertical);
        hero.SetPadding(Dp(18), Dp(16), Dp(18), Dp(16));
        hero.LayoutParameters = new LinearLayout.LayoutParams(-1, -2) { BottomMargin = Dp(14) };

        var heroLeft = Column();
        var preferences = GetPreferences(FileCreationMode.Private)!;
        var playerLabel = Label("Player name", 13, true);
        playerLabel.SetPadding(0, 0, 0, Dp(4));
        heroLeft.AddView(playerLabel);
        var playerName = new EditText(this)
        {
            Text = OpenRailed.Core.Input.PlayerIdentity.Normalize(preferences.GetString("player_name", "Player")),
            TextSize = 16 * LauncherScale,
            Background = Surface(CardInnerColor),
            InputType = global::Android.Text.InputTypes.ClassText | global::Android.Text.InputTypes.TextVariationPersonName
        };
        playerName.SetSingleLine(true);
        playerName.SetFilters([new global::Android.Text.InputFilterLengthFilter(24)]);
        playerName.SetTextColor(TextColor);
        playerName.SetPadding(Dp(12), Dp(6), Dp(12), Dp(6));
        playerName.TextChanged += (_, _) => preferences.Edit()!.PutString("player_name", OpenRailed.Core.Input.PlayerIdentity.Normalize(playerName.Text))!.Apply();
        heroLeft.AddView(playerName, new LinearLayout.LayoutParams(-1, Dp(44)));
        launchSummary = Label("", 12.5f);
        launchSummary.SetPadding(0, Dp(8), 0, 0);
        heroLeft.AddView(launchSummary);
        hero.AddView(heroLeft, new LinearLayout.LayoutParams(0, -2, 1.35f) { RightMargin = Dp(16) });

        play = ActionButton("▶  PLAY", StartGame, AccentColor);
        play.TextSize = 22 * LauncherScale;
        play.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(66), 1);
        hero.AddView(play);
        page.AddView(hero);

        var dataCard = Card("Game Data");
        dataCard.LayoutParameters = new LinearLayout.LayoutParams(-1, -2) { BottomMargin = Dp(14) };
        var dataHeading = dataCard.GetChildAt(0)!;
        dataCard.RemoveView(dataHeading);
        var dataHeader = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        dataHeader.SetGravity(GravityFlags.CenterVertical);
        dataHeader.AddView(dataHeading, new LinearLayout.LayoutParams(0, -2, 1));
        var dataInfo = ActionButton("?", ShowGameDataGuide);
        dataInfo.ContentDescription = "How to import game data";
        dataInfo.TextSize = 16 * LauncherScale;
        dataHeader.AddView(dataInfo, new LinearLayout.LayoutParams(Dp(40), Dp(38)) { LeftMargin = Dp(8) });
        dataCard.AddView(dataHeader);

        status = Label("Checking installation…", 14.5f, true);
        status.SetTextColor(ReadyColor);
        dataCard.AddView(status);
        dataCard.AddView(ActionButton("Import Game Installation ZIP", () => ImportZip(InstallationRequest), ReadyColor));
        dataCard.AddView(Label("Select your Windows Unrailed! installation ZIP. Need help? Tap ?.", 12.5f));
        dataCard.AddView(BuildImportPanel());
        page.AddView(dataCard);

        var utilityRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };

        var savesCard = Card("Save Data");
        var saveActions = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { ActionButton("Import Saves", () => ImportZip(SaveImportRequest)), ActionButton("Export Saves", ExportSaves) })
        {
            button.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(42), 1) { RightMargin = Dp(8) };
            saveActions.AddView(button);
        }
        savesCard.AddView(saveActions);
        saveStatus = Label("Saves & touch profiles stay separate from game data.", 12.5f);
        savesCard.AddView(saveStatus);
        utilityRow.AddView(savesCard, new LinearLayout.LayoutParams(0, -1, 1.25f) { RightMargin = Dp(14) });

        var updatesCard = Card("Updates");
        homeUpdateStatus = Label("Ready to check GitHub Releases.", 12.5f);
        updatesCard.AddView(homeUpdateStatus);
        var quickCheck = ActionButton("Check Updates", () => _ = CheckForUpdates());
        quickCheck.LayoutParameters = new LinearLayout.LayoutParams(-1, Dp(42)) { TopMargin = Dp(4) };
        updatesCard.AddView(quickCheck);
        utilityRow.AddView(updatesCard, new LinearLayout.LayoutParams(0, -1, 1));

        page.AddView(utilityRow);
    }

    private void RefreshLaunchSummary()
    {
        if (launchSummary is null) return;
        var preferences = GetPreferences(FileCreationMode.Private)!;
        var native = preferences.GetBoolean("custom_native", false);
        var resText = native ? "Native" : $"{preferences.GetInt("custom_width", 1280)}×{preferences.GetInt("custom_height", 720)}";
        var fps = preferences.GetInt("custom_fps", 60);
        var backendName = Math.Clamp(preferences.GetInt("graphics_backend", 0), 0, 2) switch
        {
            1 => "OpenGL",
            2 => "Vulkan",
            _ => "Auto"
        };
        var mode = Math.Clamp(preferences.GetInt("input_mode", preferences.GetBoolean("touch_mode", true) ? 0 : 1), 0, 3);
        var modeName = mode switch
        {
            0 => "Touch",
            1 => "Gamepad",
            2 => "Keyboard",
            _ => "Multi"
        };
        launchSummary.Text = $"{resText} · {fps} FPS · {backendName} · {modeName}";
    }

    private void ShowGameDataGuide()
    {
        var instructions = Label("1. Install your own compatible Windows copy of Unrailed! on your computer. In Steam, open the game's Properties → Installed Files → Browse.\n\n2. Create a ZIP containing the complete installation folder. Keep UnrailedGame.exe, its DLL files and the Content folder together. An EXE by itself, an installer or a ZIP of decompiled source files will not work.\n\n3. Copy the ZIP to your phone, for example into Downloads, using USB or your preferred file transfer method. Keep enough free space for both the ZIP and the extracted installation.\n\n4. Tap Import Game Installation ZIP and select that ZIP. Keep OpenRailed open while it validates and prepares the game. The first import can take several minutes. If preparation fails, tap Details to inspect the console log.\n\n5. When Game data is ready, enter your player name and press PLAY. Settings and Controls can be configured before launch.\n\nOpenRailed does not download the original game for you. Game code and content are prepared from the ZIP you provide and stored on your device. Game ZIP reimports preserve saves and control layouts; use Export Saves for a separate backup.", 15);
        instructions.SetPadding(Dp(20), Dp(12), Dp(20), Dp(16));
        var scroll = new ScrollView(this);
        scroll.AddView(instructions);
        new AlertDialog.Builder(this)!.SetTitle("Import your game data")!.SetView(scroll)!.SetPositiveButton("Got it", (_, _) => { })!.Show();
    }

    private void BuildControlsPage()
    {
        var page = Card("Controls");
        pages.Add("Controls", page);
        var preferences = GetPreferences(FileCreationMode.Private)!;
        var selectedMode = Math.Clamp(preferences.GetInt("input_mode", preferences.GetBoolean("touch_mode", true) ? 0 : 1), 0, 3);
        page.AddView(Label("Mode", 18, true));
        var modeRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var modeButtons = new List<Button>();
        var multiPanel = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        CheckBox SourceChoice(string title, string key)
        {
            var choice = new CheckBox(this) { Text = title, Checked = preferences.GetBoolean(key, true), TextSize = 15 * LauncherScale };
            choice.SetTextColor(TextColor);
            multiPanel.AddView(choice, new LinearLayout.LayoutParams(0, Dp(44), 1));
            return choice;
        }
        var multiTouch = SourceChoice("Touch", "multi_touch");
        var multiGamepad = SourceChoice("Gamepad", "multi_gamepad");
        var multiKeyboard = SourceChoice("Keyboard", "multi_keyboard");
        var modeStatus = Label("", 13.5f);
        var touchContent = Column();
        var gamepadContent = Column();
        var keyboardContent = Label("Keyboard: WASD / arrows to move, Space to use and join, Shift to dash, G / H to change skin and Esc for menus.", 14.5f);
        void RefreshModes()
        {
            var sources = OpenRailed.Core.Input.MobileInputSelection.Resolve(selectedMode, multiTouch.Checked, multiGamepad.Checked, multiKeyboard.Checked);
            multiPanel.Visibility = selectedMode == 3 ? ViewStates.Visible : ViewStates.Gone;
            touchContent.Visibility = sources.HasFlag(OpenRailed.Core.Input.MobileInputSources.Touch) ? ViewStates.Visible : ViewStates.Gone;
            gamepadContent.Visibility = sources.HasFlag(OpenRailed.Core.Input.MobileInputSources.Gamepad) ? ViewStates.Visible : ViewStates.Gone;
            keyboardContent.Visibility = sources.HasFlag(OpenRailed.Core.Input.MobileInputSources.Keyboard) ? ViewStates.Visible : ViewStates.Gone;
            for (var index = 0; index < modeButtons.Count; index++) StyleChoice(modeButtons[index], index == selectedMode);
            modeStatus.Text = sources == OpenRailed.Core.Input.MobileInputSources.None ? "Select at least one input source." : "Applies to the next game session. Multi allows enabled sources to join as separate local players.";
            RefreshLaunchSummary();
        }
        for (var index = 0; index < 4; index++)
        {
            var mode = index;
            var button = ActionButton(new[] { "Touch", "Gamepad", "Keyboard", "Multi" }[index], () =>
            {
                selectedMode = mode;
                preferences.Edit()!.PutInt("input_mode", mode)!.PutBoolean("touch_mode", mode == 0 || mode == 3 && multiTouch.Checked)!.Apply();
                RefreshModes();
            });
            button.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(46), 1) { RightMargin = Dp(8) };
            modeRow.AddView(button);
            modeButtons.Add(button);
        }
        void SaveSources()
        {
            preferences.Edit()!.PutBoolean("multi_touch", multiTouch.Checked)!.PutBoolean("multi_gamepad", multiGamepad.Checked)!.PutBoolean("multi_keyboard", multiKeyboard.Checked)!.PutBoolean("touch_mode", selectedMode == 0 || selectedMode == 3 && multiTouch.Checked)!.Apply();
            RefreshModes();
        }
        multiTouch.CheckedChange += (_, _) => SaveSources();
        multiGamepad.CheckedChange += (_, _) => SaveSources();
        multiKeyboard.CheckedChange += (_, _) => SaveSources();
        page.AddView(modeRow);
        page.AddView(multiPanel);
        page.AddView(modeStatus);
        gamepadContent.AddView(Label("Gamepad layout", 18, true));
        var layouts = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var xbox = ActionButton("Xbox", () => { });
        var playstation = ActionButton("PlayStation", () => { });
        void SelectLayout(int style)
        {
            preferences.Edit()!.PutInt("gamepad_style", style)!.Apply();
            StyleChoice(xbox, style == 0);
            StyleChoice(playstation, style == 1);
        }
        xbox.Click += (_, _) => SelectLayout(0);
        playstation.Click += (_, _) => SelectLayout(1);
        foreach (var button in new[] { xbox, playstation })
        {
            button.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(46), 1) { RightMargin = Dp(8) };
            layouts.AddView(button);
        }
        SelectLayout(Math.Clamp(preferences.GetInt("gamepad_style", 0), 0, 1));
        gamepadContent.AddView(layouts);
        gamepadContent.AddView(Label("Multiple connected gamepads use the native game input system. Choose the layout matching your controller's current connection mode.", 13.5f));
        page.AddView(gamepadContent);
        page.AddView(keyboardContent);
        page.AddView(touchContent);
        touchContent.AddView(Label("Touch layout", 18, true));
        touchContent.AddView(Label("Tap EDIT in game to move, resize and fade controls. Skin controls appear in character selection menus and can always be edited.", 14.5f));
        touchContent.AddView(Label("Touch profiles", 18, true));
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var slot = ActionButton("Profile 1", () => { });
        slot.Click += (_, _) => { profileSlot = (profileSlot + 1) % 3; slot.Text = $"Profile {profileSlot + 1}"; RefreshProfileStatus(); };
        foreach (var button in new[] { slot, ActionButton("Save layout", () => ChangeProfile(false)), ActionButton("Load layout", () => ChangeProfile(true)) })
        {
            button.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(46), 1) { RightMargin = Dp(8) };
            row.AddView(button);
        }
        touchContent.AddView(row);
        profileStatus = Label("");
        touchContent.AddView(profileStatus);
        RefreshProfileStatus();
        touchContent.AddView(Label("Tap EMOTE and select an expression. Tap the wheel center for more pages.", 13.5f));
        RefreshModes();
    }

    private string ProfilePath => Path.Combine(FilesDir!.AbsolutePath, "TouchProfiles", $"profile-{profileSlot + 1}.json");

    private void RefreshProfileStatus() => profileStatus.Text = File.Exists(ProfilePath) ? "Saved layout available" : "Empty profile";

    private void ChangeProfile(bool load)
    {
        try
        {
            using var lease = GameInstallationPaths.AcquireLease(this);
            var active = Path.Combine(FilesDir!.AbsolutePath, "GameState", "mobile-controls.json");
            if (load && !File.Exists(ProfilePath)) throw new InvalidOperationException("This profile is empty. Save a layout first.");
            MobileControlLayout.Load(load ? ProfilePath : active).Save(load ? active : ProfilePath);
            profileStatus.Text = load ? "Layout loaded. Launch the game to use it." : "Current layout saved.";
        }
        catch (IOException)
        {
            profileStatus.Text = "Close the running game and wait for any import to finish before changing profiles.";
        }
        catch (Exception exception)
        {
            profileStatus.Text = exception.Message;
        }
    }

    private void BuildSettingsPage()
    {
        var page = Column();
        pages.Add("Settings", page);
        var display = Card("Game resolution");
        page.AddView(display);
        display.AddView(Label("Choose a render size or enter your own dimensions.", 13.5f));
        var preferences = GetPreferences(FileCreationMode.Private)!;
#pragma warning disable CA1422
        var mode = OperatingSystem.IsAndroidVersionAtLeast(30) ? Display?.GetMode() : WindowManager?.DefaultDisplay?.GetMode();
#pragma warning restore CA1422
        var metrics = Resources!.DisplayMetrics!;
        var screenWidth = Math.Max(mode?.PhysicalWidth ?? metrics.WidthPixels, mode?.PhysicalHeight ?? metrics.HeightPixels);
        var screenHeight = Math.Min(mode?.PhysicalWidth ?? metrics.WidthPixels, mode?.PhysicalHeight ?? metrics.HeightPixels);
        var native = preferences.GetBoolean("custom_native", false);
        var selectedSize = native ? "Native" : "Custom";
        var sizeButtons = new Dictionary<string, Button>();
        EditText NumberField(LinearLayout parent, string title, string key, int fallback)
        {
            var column = Column();
            column.AddView(Label(title, 13, true));
            var field = new EditText(this) { Text = preferences.GetInt(key, fallback).ToString(), InputType = global::Android.Text.InputTypes.ClassNumber, TextSize = 15.5f * LauncherScale, Background = Surface(CardInnerColor) };
            field.SetSingleLine(true);
            field.SetTextColor(TextColor);
            field.SetPadding(Dp(12), Dp(4), Dp(12), Dp(4));
            column.AddView(field, new LinearLayout.LayoutParams(-1, Dp(44)));
            parent.AddView(column, new LinearLayout.LayoutParams(0, -2, 1) { RightMargin = Dp(8) });
            return field;
        }
        var fields = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var width = NumberField(fields, "Width", "custom_width", 1280);
        var height = NumberField(fields, "Height", "custom_height", 720);
        var applyResolution = ActionButton("Apply", () => { });
        fields.AddView(applyResolution, new LinearLayout.LayoutParams(Dp(104), Dp(44)) { Gravity = GravityFlags.Bottom });
        var resolutionStatus = Label("", 13);
        var choosingSize = false;
        void RefreshResolution()
        {
            width.Enabled = height.Enabled = !native;
            width.Alpha = height.Alpha = native ? 0.5f : 1;
            foreach (var pair in sizeButtons) StyleChoice(pair.Value, pair.Key == selectedSize);
            resolutionStatus.Text = native ? $"Screen resolution · {screenWidth} × {screenHeight} · locked" : "Custom size · width 240–7680 · height 240–4320";
        }
        void SelectSize(string name, int targetHeight)
        {
            choosingSize = true;
            width.ClearFocus();
            height.ClearFocus();
            selectedSize = name;
            native = name == "Native";
            if (name != "Custom")
            {
                var h = native ? screenHeight : targetHeight;
                var w = native ? screenWidth : (int)Math.Round(h * (double)screenWidth / screenHeight / 2) * 2;
                width.Text = Math.Clamp(w, 240, 7680).ToString();
                height.Text = Math.Clamp(h, 240, 4320).ToString();
            }
            choosingSize = false;
            RefreshResolution();
        }
        void CustomSizeChanged()
        {
            if (choosingSize || native) return;
            selectedSize = "Custom";
            RefreshResolution();
        }
        width.TextChanged += (_, _) => CustomSizeChanged();
        height.TextChanged += (_, _) => CustomSizeChanged();
        void SizeRow((string Name, int Height)[] choices)
        {
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            foreach (var choice in choices)
            {
                var button = ActionButton(choice.Name, () => SelectSize(choice.Name, choice.Height));
                button.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(42), 1) { RightMargin = Dp(8), BottomMargin = Dp(8) };
                sizeButtons.Add(choice.Name, button);
                row.AddView(button);
            }
            display.AddView(row);
        }
        SizeRow(new[] { ("Native", screenHeight), ("75%", screenHeight * 3 / 4), ("50%", screenHeight / 2), ("Custom", 0) });
        SizeRow(new[] { ("540p", 540), ("720p", 720), ("1080p", 1080), ("1440p", 1440) });
        display.AddView(fields);
        display.AddView(resolutionStatus);
        if (native) SelectSize("Native", screenHeight);
        else RefreshResolution();

        var performance = Card("Rendering");
        performance.LayoutParameters = new LinearLayout.LayoutParams(-1, -2) { TopMargin = Dp(12) };
        page.AddView(performance);
        var frameFields = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var fps = NumberField(frameFields, "FPS limit · 15–1000", "custom_fps", 60);
        performance.AddView(frameFields);
        var qualityRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var qualityColumn = Column();
        qualityColumn.AddView(Label("Graphics quality", 13, true));
        var quality = new Spinner(this) { Background = Surface(CardInnerColor) };
        var qualityValues = new[] { 5, 0, 1, 2, 3, 4 };
        var qualityAdapter = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleSpinnerItem, new[] { "Very low", "Low", "Medium", "High · not recommended", "Ultra · not recommended", "Ultra (2×) · not recommended" });
        qualityAdapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        quality.Adapter = qualityAdapter;
        quality.SetSelection(Array.IndexOf(qualityValues, Math.Clamp(preferences.GetInt("custom_quality", 5), 0, 5)));
        quality.ItemSelected += (_, _) =>
        {
            if (quality.GetChildAt(0) is not TextView text) return;
            text.SetTextColor(TextColor);
            text.TextSize = 15.5f * LauncherScale;
        };
        qualityColumn.AddView(quality, new LinearLayout.LayoutParams(-1, Dp(44)));
        frameFields.AddView(qualityColumn, new LinearLayout.LayoutParams(0, -2, 1) { RightMargin = Dp(8) });
        var backendColumn = Column();
        backendColumn.AddView(Label("Graphics backend", 13, true));
        var backend = new Spinner(this) { Background = Surface(CardInnerColor) };
        var backendAdapter = new ArrayAdapter<string>(this, global::Android.Resource.Layout.SimpleSpinnerItem, new[] { "Auto", "OpenGL ES", "Vulkan" });
        backendAdapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        backend.Adapter = backendAdapter;
        backend.SetSelection(Math.Clamp(preferences.GetInt("graphics_backend", 0), 0, 2));
        backend.ItemSelected += (_, _) =>
        {
            if (backend.GetChildAt(0) is not TextView text) return;
            text.SetTextColor(TextColor);
            text.TextSize = 15.5f * LauncherScale;
        };
        backendColumn.AddView(backend, new LinearLayout.LayoutParams(-1, Dp(44)));
        frameFields.AddView(backendColumn, new LinearLayout.LayoutParams(0, -2, 1));
        performance.AddView(Label("High and higher can severely reduce FPS. Medium or lower is recommended for phones. Use Vulkan if OpenGL ES omits terrain or menus.", 12.5f));
        performance.AddView(qualityRow);
        var vsync = new CheckBox(this) { Text = "VSync", Checked = preferences.GetBoolean("vsync", false), TextSize = 15 * LauncherScale };
        vsync.SetTextColor(TextColor);
        vsync.ButtonTintList = global::Android.Content.Res.ColorStateList.ValueOf(ReadyColor);
        qualityRow.AddView(vsync, new LinearLayout.LayoutParams(0, Dp(44), 1));

        var showFps = new CheckBox(this) { Text = "Show FPS", Checked = preferences.GetBoolean("show_fps", false), TextSize = 15 * LauncherScale };
        showFps.SetTextColor(TextColor);
        showFps.ButtonTintList = global::Android.Content.Res.ColorStateList.ValueOf(ReadyColor);
        qualityRow.AddView(showFps, new LinearLayout.LayoutParams(0, Dp(44), 1));
        performance.AddView(Label("Move the FPS display with EDIT in game. Changes apply on the next launch.", 12.5f));
        var savedStatus = Label("", 14);
        void SaveSettings()
        {
            width.Error = height.Error = fps.Error = null;
            if (!int.TryParse(width.Text, out var w) || w is < 240 or > 7680) { width.Error = "Enter a width from 240 to 7680."; return; }
            if (!int.TryParse(height.Text, out var h) || h is < 240 or > 4320) { height.Error = "Enter a height from 240 to 4320."; return; }
            if (!int.TryParse(fps.Text, out var f) || f is < 15 or > 1000) { fps.Error = "Enter an FPS limit from 15 to 1000."; return; }
            preferences.Edit()!.PutInt("custom_width", w)!.PutInt("custom_height", h)!.PutInt("custom_fps", f)!.PutInt("custom_quality", qualityValues[quality.SelectedItemPosition])!.PutInt("graphics_backend", Math.Clamp(backend.SelectedItemPosition, 0, 2))!.PutBoolean("custom_native", native)!.PutBoolean("show_fps", showFps.Checked)!.PutBoolean("vsync", vsync.Checked)!.PutInt("graphics", 4)!.Apply();
            savedStatus.Text = $"Saved: {w / 2 * 2} × {h / 2 * 2} · {f} FPS. Restart the game to apply.";
            Toast.MakeText(this, "Settings saved.", ToastLength.Short)?.Show();
            resolutionStatus.Text = $"Saved · {w / 2 * 2} × {h / 2 * 2} · {f} FPS · applies on next launch";
            RefreshLaunchSummary();
        }
        applyResolution.Click += (_, _) => SaveSettings();
        performance.AddView(ActionButton("Save settings", SaveSettings, AccentColor));
        performance.AddView(savedStatus);

        var onlineCard = Card("Online Multiplayer");
        onlineCard.LayoutParameters = new LinearLayout.LayoutParams(-1, -2) { TopMargin = Dp(12) };
        page.AddView(onlineCard);
        var relayMode = GetRelayMode(preferences);
        var modeButtons = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Horizontal };
        var autoRelayBtn = ActionButton("Automatic (Recommended)", () => { });
        var customRelayBtn = ActionButton("Custom Server", () => { });
        autoRelayBtn.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(44), 1) { RightMargin = Dp(8), BottomMargin = Dp(8) };
        customRelayBtn.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(44), 1) { BottomMargin = Dp(8) };
        modeButtons.AddView(autoRelayBtn);
        modeButtons.AddView(customRelayBtn);
        onlineCard.AddView(modeButtons);

        onlineServerStatus = Label("Checking automatic online server…", 13.5f);
        onlineCard.AddView(onlineServerStatus);

        var autoPanel = Column();
        autoPanel.AddView(Label("Automatically discovers the default OpenRailed relay and wakes it up before play.", 13));
        autoPanel.AddView(ActionButton("Refresh & Test Automatic Server", () => _ = RefreshAutoRelayAsync(probe: true)));
        onlineCard.AddView(autoPanel);

        var customPanel = Column();
        customPanel.AddView(Label("All online players using a custom server need the same OpenRailed relay address.", 13));
        var relay = new EditText(this)
        {
            Text = preferences.GetString("relay_endpoint", ""),
            Hint = "wss://server.example/session",
            TextSize = 15.5f * LauncherScale,
            Background = Surface(CardInnerColor),
            InputType = global::Android.Text.InputTypes.ClassText | global::Android.Text.InputTypes.TextVariationUri
        };
        relay.SetSingleLine(true);
        relay.SetTextColor(TextColor);
        relay.SetHintTextColor(MutedColor);
        relay.SetPadding(Dp(12), Dp(6), Dp(12), Dp(6));
        customPanel.AddView(relay, new LinearLayout.LayoutParams(-1, Dp(46)) { BottomMargin = Dp(8) });
        var customActions = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Horizontal };
        var saveCustom = ActionButton("Save server", () =>
        {
            var value = (relay.Text ?? "").Trim();
            if (value.Length > 0 && !OpenRailed.GameAdapter.OnlineEndpointPolicy.IsValid(value)) { relay.Error = "Use wss:// for online servers. Local testing may use ws://localhost."; return; }
            preferences.Edit()!.PutString("relay_endpoint", value)!.PutInt("relay_mode", 1)!.Apply();
            SetOnlineServerStatus(value.Length > 0 ? "Custom server saved. Restart the game to apply." : "Custom server cleared.", value.Length > 0 ? true : null);
            Toast.MakeText(this, "Online server saved. Restart the game to apply.", ToastLength.Long)?.Show();
        });
        saveCustom.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(44), 1) { RightMargin = Dp(8) };
        var testCustom = ActionButton("Test connection", () => _ = TestRelayEndpointAsync((relay.Text ?? "").Trim()));
        testCustom.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(44), 1);
        customActions.AddView(saveCustom);
        customActions.AddView(testCustom);
        customPanel.AddView(customActions);
        onlineCard.AddView(customPanel);

        void ApplyRelayModeUi(int selected, bool triggerProbe)
        {
            relayMode = selected;
            preferences.Edit()!.PutInt("relay_mode", selected)!.Apply();
            StyleChoice(autoRelayBtn, selected == 0);
            StyleChoice(customRelayBtn, selected == 1);
            autoPanel.Visibility = selected == 0 ? ViewStates.Visible : ViewStates.Gone;
            customPanel.Visibility = selected == 1 ? ViewStates.Visible : ViewStates.Gone;
            if (selected == 0)
            {
                if (triggerProbe) _ = RefreshAutoRelayAsync(probe: true);
            }
            else
            {
                var currentCustom = (relay.Text ?? "").Trim();
                SetOnlineServerStatus(currentCustom.Length > 0 ? $"Using custom server: {currentCustom}" : "Enter a wss:// server address and save.");
            }
        }
        autoRelayBtn.Click += (_, _) => ApplyRelayModeUi(0, true);
        customRelayBtn.Click += (_, _) => ApplyRelayModeUi(1, false);
        ApplyRelayModeUi(relayMode, false);
    }

    private void BuildAboutPage()
    {
        var page = Card("OpenRailed");
        pages.Add("About", page);
        page.AddView(Label($"Version {InstalledVersion} · Android ARM64", 16.5f));
        page.AddView(Label("Import your compatible Windows game installation ZIP from the Play tab, wait for preparation, then press PLAY. Existing prepared installations remain available after an app update.", 14.5f));
        page.AddView(ActionButton("Licenses and notices", ShowLicenses));
        page.AddView(Label("Audio Engine: FMOD Studio by Firelight Technologies Pty Ltd.", 13.5f));
        page.AddView(Label("Development status", 18, true));
        page.AddView(Label("Local game preparation, touch/gamepad/keyboard controls, LAN multiplayer, and independent WebSocket online relay are supported. Updates are checked through GitHub Releases.", 14.5f));
        page.AddView(ActionButton("Advanced import options", () => new global::Android.App.AlertDialog.Builder(this)!
            .SetTitle("Advanced import")!
            .SetItems(new[] { "Prepared code package (test)", "Content only (test)" }, (_, args) => ImportZip(args.Which == 0 ? RuntimeRequest : ContentRequest))!
            .SetNegativeButton("Cancel", (_, _) => { })!.Show()));
    }
}
