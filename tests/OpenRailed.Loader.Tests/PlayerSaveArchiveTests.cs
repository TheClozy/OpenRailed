using System.IO.Compression;
using OpenRailed.GameAdapter;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class PlayerSaveArchiveTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "OpenRailed.SaveTests", Guid.NewGuid().ToString("N"));

    public PlayerSaveArchiveTests() => Directory.CreateDirectory(root);

    private string Prepare(string name, string value)
    {
        var folder = Path.Combine(root, name);
        Directory.CreateDirectory(Path.Combine(folder, "GameState", "SaveGames"));
        Directory.CreateDirectory(Path.Combine(folder, "TouchProfiles"));
        File.WriteAllText(Path.Combine(folder, "GameState", "SaveGames", "progress.sav"), value);
        File.WriteAllText(Path.Combine(folder, "GameState", "mobile-controls.json"), "layout");
        File.WriteAllText(Path.Combine(folder, "TouchProfiles", "profile-1.json"), "profile");
        return folder;
    }

    [Fact]
    public void RoundTripRestoresSavesProfilesAndPreferencesAndBacksUpPreviousData()
    {
        var source = Prepare("source", "progress");
        var destination = Prepare("destination", "old progress");
        File.WriteAllText(Path.Combine(destination, "journal.txt"), "keep");
        var archive = Path.Combine(root, "saves.zip");
        PlayerSaveArchive.Export(source, archive, "{\"custom_fps\":240,\"graphics_backend\":2,\"touch_mode\":true,\"input_mode\":3,\"gamepad_style\":1,\"multi_touch\":true,\"multi_gamepad\":true,\"multi_keyboard\":true,\"player_name\":\"Test Player\",\"show_fps\":true,\"vsync\":true,\"quality_labels_v2\":true}");
        var preferences = PlayerSaveArchive.Import(archive, destination);
        Assert.Contains("240", preferences);
        Assert.Contains("Test Player", preferences);
        Assert.Contains("show_fps", preferences);
        using var restoredPreferences = System.Text.Json.JsonDocument.Parse(preferences);
        Assert.Equal(2, restoredPreferences.RootElement.GetProperty("graphics_backend").GetInt32());
        Assert.True(restoredPreferences.RootElement.GetProperty("vsync").GetBoolean());
        Assert.True(restoredPreferences.RootElement.GetProperty("quality_labels_v2").GetBoolean());
        Assert.Equal("progress", File.ReadAllText(Path.Combine(destination, "GameState", "SaveGames", "progress.sav")));
        Assert.Equal("profile", File.ReadAllText(Path.Combine(destination, "TouchProfiles", "profile-1.json")));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(destination, "journal.txt")));
        Assert.Contains(Directory.GetFiles(Path.Combine(destination, "SaveBackups"), "progress.sav", SearchOption.AllDirectories), path => File.ReadAllText(path) == "old progress");
        using var zip = ZipFile.OpenRead(archive);
        Assert.DoesNotContain(zip.Entries, entry => entry.FullName.Contains("Installation"));
    }

    [Theory]
    [InlineData("../outside.sav")]
    [InlineData("GameState/../outside.sav")]
    [InlineData("GameState/SaveGames/PROGRESS.SAV")]
    [InlineData("Installation/Runtime/UnrailedPC.dll")]
    public void RejectsUnsafeOrUnrelatedEntriesWithoutChangingExistingSaves(string entry)
    {
        var source = Prepare("source", "new");
        var destination = Prepare("destination", "old");
        var archive = Path.Combine(root, "saves.zip");
        PlayerSaveArchive.Export(source, archive, "{}");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
        {
            using var output = new StreamWriter(zip.CreateEntry(entry).Open());
            output.Write("bad");
        }
        Assert.Throws<InvalidDataException>(() => PlayerSaveArchive.Import(archive, destination));
        Assert.Equal("old", File.ReadAllText(Path.Combine(destination, "GameState", "SaveGames", "progress.sav")));
    }

    [Fact]
    public void CorruptSavePayloadCannotReplaceCurrentProgress()
    {
        var source = Prepare("source", "new");
        var destination = Prepare("destination", "old");
        var archive = Path.Combine(root, "saves.zip");
        PlayerSaveArchive.Export(source, archive, "{}");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
        {
            zip.GetEntry("GameState/SaveGames/progress.sav")!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("GameState/SaveGames/progress.sav").Open());
            writer.Write("corrupt");
        }
        Assert.Throws<InvalidDataException>(() => PlayerSaveArchive.Import(archive, destination));
        Assert.Equal("old", File.ReadAllText(Path.Combine(destination, "GameState", "SaveGames", "progress.sav")));
    }

    [Theory]
    [InlineData("{\"custom_fps\":0}")]
    [InlineData("{\"graphics_backend\":3}")]
    [InlineData("{\"touch_mode\":\"true\"}")]
    [InlineData("{\"unknown\":1}")]
    public void InvalidPreferencesCannotPartiallyRestoreSaves(string preferences)
    {
        var source = Prepare("source", "new");
        var destination = Prepare("destination", "old");
        var archive = Path.Combine(root, "saves.zip");
        PlayerSaveArchive.Export(source, archive, preferences);
        Assert.Throws<InvalidDataException>(() => PlayerSaveArchive.Import(archive, destination));
        Assert.Equal("old", File.ReadAllText(Path.Combine(destination, "GameState", "SaveGames", "progress.sav")));
    }

    [Fact]
    public void ExportDoesNotDisclosePrivateServerAddress()
    {
        var archive = Path.Combine(root, "private.zip");
        PlayerSaveArchive.Export(Prepare("source", "new"), archive, "{\"relay_endpoint\":\"wss://private.example/session\",\"custom_fps\":144}");
        using var zip = ZipFile.OpenRead(archive);
        using var reader = new StreamReader(zip.GetEntry("launcher.json")!.Open());
        var preferences = reader.ReadToEnd();
        Assert.DoesNotContain("private.example", preferences);
        Assert.DoesNotContain("relay_endpoint", preferences);
        Assert.Contains("144", preferences);
    }

    [Fact]
    public void RepeatedImportsRetainTwoBackupsAndLatestProgress()
    {
        var archive = Path.Combine(root, "repeat.zip");
        var source = Prepare("source", "new");
        var destination = Prepare("destination", "old");
        PlayerSaveArchive.Export(source, archive, "{}");
        for (var index = 0; index < 5; index++)
        {
            File.WriteAllText(Path.Combine(destination, "GameState", "SaveGames", "progress.sav"), "previous-" + index);
            PlayerSaveArchive.Import(archive, destination);
        }
        Assert.Equal(2, Directory.GetDirectories(Path.Combine(destination, "SaveBackups")).Length);
        Assert.Contains(Directory.GetFiles(Path.Combine(destination, "SaveBackups"), "progress.sav", SearchOption.AllDirectories), path => File.ReadAllText(path) == "previous-4");
        Assert.Equal("new", File.ReadAllText(Path.Combine(destination, "GameState", "SaveGames", "progress.sav")));
    }

    public void Dispose() => Directory.Delete(root, true);
}
