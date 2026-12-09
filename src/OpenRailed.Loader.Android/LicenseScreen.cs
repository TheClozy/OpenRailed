using global::Android.App;
using global::Android.Widget;

namespace OpenRailed.Mobile;

public sealed partial class LoaderLauncherActivity
{
    private void ShowLicenses()
    {
        var files = Assets!.List("licenses")!.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
        new AlertDialog.Builder(this)!
            .SetTitle("Licenses and notices")!
            .SetItems(files.Select(Path.GetFileNameWithoutExtension).ToArray()!, (_, args) => ShowLicense(files[args.Which]))!
            .SetNegativeButton("Close", (_, _) => { })!.Show();
    }

    private void ShowLicense(string file)
    {
        using var input = Assets!.Open("licenses/" + file);
        using var reader = new StreamReader(input);
        var text = new TextView(this) { Text = reader.ReadToEnd(), TextSize = 14 };
        text.SetTextColor(TextColor);
        text.SetPadding(Dp(20), Dp(16), Dp(20), Dp(16));
        var scroll = new ScrollView(this);
        scroll.AddView(text);
        new AlertDialog.Builder(this)!.SetTitle(Path.GetFileNameWithoutExtension(file))!.SetView(scroll)!
            .SetPositiveButton("Close", (_, _) => { })!.Show();
    }
}
