using System.Text.Json;
using global::Android.App;
using global::Android.Content;
using global::Android.Widget;
using OpenRailed.GameAdapter;
using OpenRailed.Loader;

namespace OpenRailed.Mobile;

public sealed partial class LoaderLauncherActivity
{
    private const int SaveImportRequest = 404;
    private const int SaveExportRequest = 405;
    private static readonly string[] IntegerSettings = ["graphics", "custom_width", "custom_height", "custom_fps", "custom_quality", "graphics_backend", "input_mode", "gamepad_style", "relay_mode"];
    private static readonly string[] BooleanSettings = ["custom_native", "custom_shadows", "touch_mode", "multi_touch", "multi_gamepad", "multi_keyboard", "show_fps", "vsync", "quality_labels_v2", "check_updates", "preview_updates"];
    private TextView saveStatus = null!;

    private void ExportSaves()
    {
        if (importing) return;
        using var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/zip");
        intent.PutExtra(Intent.ExtraTitle, "OpenRailed-Saves-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zip");
        StartActivityForResult(intent, SaveExportRequest);
    }

    private async Task TransferSaves(int request, global::Android.Net.Uri uri)
    {
        if (importing || Interlocked.CompareExchange(ref importInProgress, 1, 0) != 0) return;
        importing = true;
        play.Enabled = false;
        var temporary = Path.Combine(CacheDir!.AbsolutePath, "save-transfer-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using var lease = AcquireSaveLease();
            saveStatus.Text = request == SaveImportRequest ? "Validating and restoring saves…" : "Exporting saves…";
            var preferences = GetPreferences(FileCreationMode.Private)!;
            if (request == SaveExportRequest)
            {
                var values = new Dictionary<string, object>();
                foreach (var key in IntegerSettings) values[key] = preferences.GetInt(key, key switch { "graphics" => 4, "custom_width" => 1280, "custom_height" => 720, "custom_fps" => 60, "custom_quality" => 5, "input_mode" => preferences.GetBoolean("touch_mode", true) ? 0 : 1, _ => 0 });
                foreach (var key in BooleanSettings) values[key] = preferences.GetBoolean(key, (key is "touch_mode" or "preview_updates" or "check_updates") || key.StartsWith("multi_", StringComparison.Ordinal));
                values["player_name"] = OpenRailed.Core.Input.PlayerIdentity.Normalize(preferences.GetString("player_name", "Player"));
                var json = JsonSerializer.Serialize(values);
                await Task.Run(() => PlayerSaveArchive.Export(FilesDir!.AbsolutePath, temporary, json));
                using var input = File.OpenRead(temporary);
                using var output = ContentResolver!.OpenOutputStream(uri, "wt") ?? throw new IOException("The destination cannot be opened.");
                await input.CopyToAsync(output);
                saveStatus.Text = "Saves and control profiles exported.";
            }
            else
            {
                using (var input = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("The selected file cannot be opened."))
                using (var output = File.Create(temporary))
                {
                    var buffer = new byte[81920];
                    long total = 0;
                    int length;
                    while ((length = await input.ReadAsync(buffer)) > 0)
                    {
                        if ((total += length) > 536870912) throw new InvalidDataException("The save ZIP is too large.");
                        await output.WriteAsync(buffer.AsMemory(0, length));
                    }
                }
                var json = await Task.Run(() => PlayerSaveArchive.Import(temporary, FilesDir!.AbsolutePath));
                using var document = JsonDocument.Parse(json);
                using var editor = preferences.Edit()!;
                foreach (var key in IntegerSettings)
                    if (document.RootElement.TryGetProperty(key, out var item) && item.TryGetInt32(out var value)) editor.PutInt(key, value);
                if (!document.RootElement.TryGetProperty("input_mode", out _) && document.RootElement.TryGetProperty("touch_mode", out var legacyMode)) editor.PutInt("input_mode", legacyMode.GetBoolean() ? 0 : 1);
                foreach (var key in BooleanSettings)
                    if (document.RootElement.TryGetProperty(key, out var item) && item.ValueKind is JsonValueKind.True or JsonValueKind.False) editor.PutBoolean(key, item.GetBoolean());
                if (document.RootElement.TryGetProperty("player_name", out var name)) editor.PutString("player_name", OpenRailed.Core.Input.PlayerIdentity.Normalize(name.GetString()));
                editor.Commit();
                if (!document.RootElement.TryGetProperty("quality_labels_v2", out _)) preferences.Edit()!.PutBoolean("quality_labels_v2", false)!.Commit();
                saveStatus.Text = "Saves restored. Previous saves were backed up on this device.";
                Toast.MakeText(this, "Saves restored successfully.", ToastLength.Long)?.Show();
                Recreate();
            }
        }
        catch (IOException exception)
        {
            saveStatus.Text = "Save transfer failed: " + exception.Message;
        }
        catch (Exception exception) { saveStatus.Text = exception.Message; }
        finally
        {
            importing = false;
            Interlocked.Exchange(ref importInProgress, 0);
            if (File.Exists(temporary)) File.Delete(temporary);
            RefreshStatus();
        }
    }

    private FileStream AcquireSaveLease()
    {
        try { return GameInstallationPaths.AcquireLease(this); }
        catch (IOException) { throw new InvalidOperationException("Quit the running game and wait for imports to finish, then retry."); }
    }
}
