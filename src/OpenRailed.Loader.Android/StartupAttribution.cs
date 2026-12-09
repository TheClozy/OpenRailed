using global::Android.Views;
using global::Android.Widget;

namespace OpenRailed.Mobile;

public sealed partial class LoaderLauncherActivity
{
    private static bool attributionShown;
    private CancellationTokenSource? startupCancellation;

    private async void ShowStartupAttribution()
    {
        if (attributionShown) { InitializeLauncher(); return; }
        var screen = new LinearLayout(this) { Orientation = Orientation.Vertical };
        screen.SetGravity(GravityFlags.Center);
        screen.SetBackgroundColor(BackgroundColor);
        screen.SetPadding(Dp(32), Dp(32), Dp(32), Dp(32));
        var logo = new ImageView(this) { ContentDescription = "FMOD logo" };
        logo.SetImageResource(Resources!.GetIdentifier("fmod_logo", "drawable", PackageName));
        logo.SetScaleType(ImageView.ScaleType.FitCenter);
        screen.AddView(logo, new LinearLayout.LayoutParams(Dp(320), Dp(96)) { BottomMargin = Dp(24) });
        screen.AddView(Label("Audio Engine: FMOD Studio by Firelight Technologies Pty Ltd.", 22));
        SetContentView(screen);
        var cancellation = startupCancellation = new CancellationTokenSource();
        try
        {
            await Task.Delay(2000, cancellation.Token);
            if (IsFinishing || IsDestroyed) return;
            attributionShown = true;
            InitializeLauncher();
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(startupCancellation, cancellation)) startupCancellation = null;
            cancellation.Dispose();
        }
    }
}
