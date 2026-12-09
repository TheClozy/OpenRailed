using System.Runtime.CompilerServices;
using System.Text.Json;

namespace OpenRailed.Mobile;

internal sealed class MobilePlayerAppearance
{
    private readonly string path;
    private readonly ConditionalWeakTable<P.PK, object> initialized = new();
    private Dictionary<string, int> choices = new(StringComparer.Ordinal);

    public MobilePlayerAppearance(string path)
    {
        this.path = path;
        try
        {
            if (File.Exists(path)) choices = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(path)) ?? choices;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
    }

    public void Update(I.Ii? scene)
    {
        if (scene is not L.Lt) return;
        var changed = false;
        foreach (var world in H.HR.Property_A_E2B82E37.Property_ak_C41551E4)
            foreach (var player in world.D<P.PK>())
            {
                var device = player.Property_BG_A04EB255;
                if (!player.Property_BK_448CF9B1 || device is null) continue;
                var key = device.d() + ":" + device.C();
                if (!initialized.TryGetValue(player, out _))
                {
                    initialized.Add(player, new object());
                    if (choices.TryGetValue(key, out var selected) && L.Lg.Property_U_472074E8.Contains(selected)) player.Property_D_0364BDF6 = selected;
                }
                var skin = player.Property_Bf_FFFB14E7;
                if (!choices.TryGetValue(key, out var previous) || previous != skin)
                {
                    choices[key] = skin;
                    changed = true;
                }
            }
        if (!changed) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(choices));
            File.Move(path + ".tmp", path, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { StartupDiagnostics.Write("Skin preference save failed", error.Message); }
    }
}
