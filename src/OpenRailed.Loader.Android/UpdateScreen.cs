using global::Android.Content;
using global::Android.Widget;
using OpenRailed.GameAdapter;

namespace OpenRailed.Mobile;

public sealed partial class LoaderLauncherActivity
{
    private static readonly HttpClient UpdateHttp = new();
    private CancellationTokenSource? updateCancellation;
    private TextView updateStatus = null!;
    private Button checkUpdates = null!;
    private Button releaseNotes = null!;
    private Button downloadUpdate = null!;
    private ReleaseUpdate? latestRelease;
    private bool checkingUpdates;
    private string InstalledVersion => PackageManager!.GetPackageInfo(PackageName!, 0)!.VersionName ?? "0.1";

    private void BuildUpdatesPage()
    {
        var page = Card("Updates");
        pages.Add("Updates", page);
        page.AddView(Label("Installed version: " + InstalledVersion, 18, true));
        updateStatus = Label("Check for new OpenRailed releases on GitHub.", 16);
        page.AddView(updateStatus);
        var preferences = GetPreferences(FileCreationMode.Private)!;
        var automatic = new CheckBox(this) { Text = "Check on launcher startup", Checked = preferences.GetBoolean("check_updates", true), TextSize = 16 * LauncherScale };
        automatic.SetTextColor(TextColor);
        automatic.CheckedChange += (_, _) => preferences.Edit()!.PutBoolean("check_updates", automatic.Checked)!.Apply();
        page.AddView(automatic);
        var previews = new CheckBox(this) { Text = "Include preview releases", Checked = preferences.GetBoolean("preview_updates", true), TextSize = 16 * LauncherScale };
        previews.SetTextColor(TextColor);
        previews.CheckedChange += (_, _) => preferences.Edit()!.PutBoolean("preview_updates", previews.Checked)!.Apply();
        page.AddView(previews);
        checkUpdates = ActionButton("Check for updates", () => _ = CheckForUpdates(), AccentColor);
        page.AddView(checkUpdates);
        releaseNotes = ActionButton("Read release notes", () => OpenUpdateLink(latestRelease?.Notes ?? ReleaseUpdateClient.ReleasesPage));
        releaseNotes.Enabled = false;
        page.AddView(releaseNotes);
        downloadUpdate = ActionButton("Download ARM64 APK", () => { if (latestRelease?.Download is { } uri) OpenUpdateLink(uri); }, ReadyColor);
        downloadUpdate.Visibility = global::Android.Views.ViewStates.Gone;
        page.AddView(downloadUpdate);
        page.AddView(ActionButton("Open GitHub Releases", () => OpenUpdateLink(ReleaseUpdateClient.ReleasesPage)));
        page.AddView(Label("Downloads open in your browser. Installation always requires your confirmation. A different signing key requires exporting saves before reinstalling.", 13));
    }

    private void OpenUpdateLink(Uri uri)
    {
        try { StartActivity(new Intent(Intent.ActionView, global::Android.Net.Uri.Parse(uri.AbsoluteUri))); }
        catch (ActivityNotFoundException) { Toast.MakeText(this, "No browser is available to open GitHub.", ToastLength.Long)?.Show(); }
    }

    private async Task CheckForUpdates()
    {
        if (checkingUpdates || IsFinishing || IsDestroyed) return;
        checkingUpdates = true;
        checkUpdates.Enabled = false;
        downloadUpdate.Visibility = global::Android.Views.ViewStates.Gone;
        releaseNotes.Enabled = false;
        updateStatus.Text = "Checking GitHub Releases…";
        if (homeUpdateStatus is not null) homeUpdateStatus.Text = "Updates: checking…";
        var cancellation = updateCancellation = new CancellationTokenSource();
        try
        {
            var result = await new ReleaseUpdateClient(UpdateHttp).Check(InstalledVersion, GetPreferences(FileCreationMode.Private)!.GetBoolean("preview_updates", true), cancellation.Token);
            if (IsFinishing || IsDestroyed) return;
            latestRelease = result.Release;
            updateStatus.Text = result.Message;
            if (homeUpdateStatus is not null) homeUpdateStatus.Text = result.Message;
            releaseNotes.Enabled = latestRelease is not null;
            var hasDownload = result.Newer && latestRelease?.Download is not null;
            downloadUpdate.Visibility = hasDownload ? global::Android.Views.ViewStates.Visible : global::Android.Views.ViewStates.Gone;
            if (updateBanner is not null)
            {
                updateBanner.Visibility = result.Newer ? global::Android.Views.ViewStates.Visible : global::Android.Views.ViewStates.Gone;
                updateBannerText.Text = result.Newer && latestRelease is not null ? $"Update available: {latestRelease.Tag}" : "Update available";
                updateBannerDownload.Visibility = hasDownload ? global::Android.Views.ViewStates.Visible : global::Android.Views.ViewStates.Gone;
            }
            if (updateHeaderButton is not null)
                updateHeaderButton.Visibility = result.Newer ? global::Android.Views.ViewStates.Visible : global::Android.Views.ViewStates.Gone;
            if (tabs.TryGetValue("Updates", out var updatesTab))
                updatesTab.Text = result.Newer ? "Updates ●" : "Updates";
        }
        catch (OperationCanceledException) { }
        finally
        {
            checkingUpdates = false;
            if (!IsFinishing && !IsDestroyed) checkUpdates.Enabled = true;
            if (ReferenceEquals(updateCancellation, cancellation)) updateCancellation = null;
            cancellation.Dispose();
        }
    }
}
