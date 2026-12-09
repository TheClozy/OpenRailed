using global::Android.Content.Res;
using global::Android.Graphics;
using global::Android.Views;
using global::Android.Widget;

namespace OpenRailed.Mobile;

public sealed partial class LoaderLauncherActivity
{
    private LinearLayout? importPanel;
    private ProgressBar? importSpinner;
    private TextView? importStage;
    private Button? importDetailsToggle;
    private Button? importCancel;
    private ScrollView? importConsoleScroll;
    private TextView? importConsoleText;
    private bool importConsoleOpen;

    private LinearLayout BuildImportPanel()
    {
        importPanel = Column();
        importPanel.Background = Surface(CardInnerColor);
        importPanel.SetPadding(Dp(14), Dp(12), Dp(14), Dp(12));
        importPanel.LayoutParameters = new LinearLayout.LayoutParams(-1, -2) { TopMargin = Dp(10) };
        importPanel.Visibility = ViewStates.Gone;

        var headerRow = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Horizontal };
        headerRow.SetGravity(GravityFlags.CenterVertical);

        importSpinner = new ProgressBar(this) { Indeterminate = true };
        importSpinner.IndeterminateTintList = ColorStateList.ValueOf(AccentColor);
        headerRow.AddView(importSpinner, new LinearLayout.LayoutParams(Dp(24), Dp(24)) { RightMargin = Dp(10) });

        importStage = Label("Copying the selected ZIP…", 14, true);
        importStage.SetTextColor(TextColor);
        importStage.SetPadding(0, 0, 0, 0);
        headerRow.AddView(importStage, new LinearLayout.LayoutParams(0, -2, 1));
        importPanel.AddView(headerRow);

        var actionsRow = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Horizontal };
        actionsRow.LayoutParameters = new LinearLayout.LayoutParams(-1, -2) { TopMargin = Dp(10) };

        importDetailsToggle = ActionButton("Details ▾", ToggleImportConsole);
        importDetailsToggle.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(40), 1) { RightMargin = Dp(8) };
        actionsRow.AddView(importDetailsToggle);

        importCancel = ActionButton("Cancel import", () =>
        {
            installationCancellation?.Cancel();
            if (importCancel is not null) importCancel.Enabled = false;
            SetImportProgress("Cancelling safely…");
        }, AlertColor);
        importCancel.LayoutParameters = new LinearLayout.LayoutParams(0, Dp(40), 1);
        actionsRow.AddView(importCancel);
        importPanel.AddView(actionsRow);

        importConsoleScroll = new ScrollView(this)
        {
            Visibility = ViewStates.Gone,
            Background = LauncherTheme.RoundedBox(Color.Rgb(14, 17, 21), LineColor, Dp(6), Math.Max(1, Dp(1)))
        };
        importConsoleScroll.SetPadding(Dp(10), Dp(8), Dp(10), Dp(8));
        importConsoleScroll.LayoutParameters = new LinearLayout.LayoutParams(-1, Dp(150)) { TopMargin = Dp(10) };

        importConsoleText = new TextView(this)
        {
            Text = "",
            TextSize = 12 * LauncherScale
        };
        importConsoleText.SetTypeface(Typeface.Monospace, TypefaceStyle.Normal);
        importConsoleText.SetTextColor(Color.Rgb(199, 211, 220));
        importConsoleText.SetTextIsSelectable(true);
        importConsoleScroll.AddView(importConsoleText);
        importPanel.AddView(importConsoleScroll);
        importConsoleOpen = false;
        return importPanel;
    }

    private void ToggleImportConsole()
    {
        if (importConsoleScroll is null || importDetailsToggle is null) return;
        importConsoleOpen = !importConsoleOpen;
        importConsoleScroll.Visibility = importConsoleOpen ? ViewStates.Visible : ViewStates.Gone;
        importDetailsToggle.Text = importConsoleOpen ? "Details ▴" : "Details ▾";
        if (importConsoleOpen) importConsoleScroll.Post(() => importConsoleScroll.FullScroll(FocusSearchDirection.Down));
    }

    private void ShowImportProgress()
    {
        if (importPanel is not null) importPanel.Visibility = ViewStates.Visible;
        if (importSpinner is not null) importSpinner.Visibility = ViewStates.Visible;
        if (importCancel is not null)
        {
            importCancel.Enabled = true;
            importCancel.Visibility = ViewStates.Visible;
        }
        if (importConsoleText is not null) importConsoleText.Text = "";
        SetImportProgress("Copying the selected ZIP…");
    }

    private void SetImportProgress(string message)
    {
        if (IsDestroyed) return;
        status.Text = message;
        if (importStage is not null) importStage.Text = message;
        if (importConsoleText is not null)
        {
            var entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
            importConsoleText.Text = string.IsNullOrEmpty(importConsoleText.Text) ? entry : $"{importConsoleText.Text}\n{entry}";
            if (importConsoleOpen) importConsoleScroll?.Post(() => importConsoleScroll.FullScroll(FocusSearchDirection.Down));
        }
    }

    private void CloseImportProgress(bool succeeded = true, string? finalMessage = null)
    {
        if (importSpinner is not null) importSpinner.Visibility = ViewStates.Gone;
        if (importCancel is not null)
        {
            importCancel.Enabled = false;
            importCancel.Visibility = ViewStates.Gone;
        }
        if (finalMessage is { Length: > 0 })
        {
            if (importStage is not null) importStage.Text = finalMessage;
            if (importConsoleText is not null)
            {
                var entry = $"[{DateTime.Now:HH:mm:ss}] {finalMessage}";
                importConsoleText.Text = string.IsNullOrEmpty(importConsoleText.Text) ? entry : $"{importConsoleText.Text}\n{entry}";
            }
        }
        if (importPanel is not null) importPanel.Visibility = succeeded ? ViewStates.Gone : ViewStates.Visible;
    }
}
