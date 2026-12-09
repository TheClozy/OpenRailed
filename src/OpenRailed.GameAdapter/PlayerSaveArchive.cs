using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenRailed.GameAdapter;

public static class PlayerSaveArchive
{
    private sealed record SaveFile(string Name, string Sha256);
    private sealed record SaveManifest(int Schema, SaveFile[] Files);
    private static readonly string[] Directories = ["GameState", "TouchProfiles"];
    private const long MaximumBytes = 536870912;

    public static void Export(string dataRoot, string archivePath, string preferencesJson)
    {
        using var output = File.Create(archivePath);
        using var zip = new ZipArchive(output, ZipArchiveMode.Create);
        var files = new List<SaveFile>();
        long total = 0;
        void Add(string name, byte[] bytes)
        {
            if (files.Count >= 4096 || bytes.Length > 67108864 || (total += bytes.Length) > MaximumBytes) throw new InvalidDataException("The save archive exceeds its size limit.");
            files.Add(new(name, Convert.ToHexString(SHA256.HashData(bytes))));
            using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            stream.Write(bytes);
        }
        foreach (var directory in Directories)
        {
            var root = Path.Combine(dataRoot, directory);
            if (!Directory.Exists(root)) continue;
            foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked save files are not supported.");
                if (new FileInfo(path).Length > 67108864) throw new InvalidDataException("A save file exceeds its size limit.");
                if (path.EndsWith(".writing", StringComparison.Ordinal) || path.EndsWith(".tmp", StringComparison.Ordinal)) continue;
                Add(directory + "/" + Path.GetRelativePath(root, path).Replace('\\', '/'), File.ReadAllBytes(path));
            }
        }
        Add("launcher.json", System.Text.Encoding.UTF8.GetBytes(PrivatePreferences(preferencesJson)));
        using var manifest = zip.CreateEntry("openrailed-save.json").Open();
        JsonSerializer.Serialize(manifest, new SaveManifest(1, files.ToArray()));
    }

    public static string Import(string archivePath, string dataRoot)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        if (zip.Entries.Count > 4097 || zip.Entries.Sum(e => e.Length) > MaximumBytes) throw new InvalidDataException("The save archive exceeds its size limit.");
        var manifestEntry = zip.GetEntry("openrailed-save.json") ?? throw new InvalidDataException("Select an OpenRailed save ZIP.");
        if (manifestEntry.Length > 1048576) throw new InvalidDataException("The save manifest is too large.");
        using var manifestStream = manifestEntry.Open();
        var manifest = JsonSerializer.Deserialize<SaveManifest>(manifestStream);
        if (manifest is not { Schema: 1, Files: not null } || manifest.Files.Length > 4096) throw new InvalidDataException("Unsupported save archive.");
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            var parts = name.Split('/');
            if (name.Contains('\\') || parts.Any(p => p is "" or "." or ".." || p.Contains(':')) || !entries.TryAdd(name, entry)) throw new InvalidDataException("The save archive contains an invalid path.");
            if (name != "openrailed-save.json" && name != "launcher.json" && !Directories.Any(d => name.StartsWith(d + "/", StringComparison.Ordinal))) throw new InvalidDataException("The save archive contains unrelated files.");
            if (entry.Length > 67108864 || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) throw new InvalidDataException("Unsupported save entry.");
        }
        if (entries.Count != manifest.Files.Length + 1 || manifest.Files.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != manifest.Files.Length) throw new InvalidDataException("The save archive inventory is invalid.");
        Directory.CreateDirectory(dataRoot);
        var stage = Path.Combine(dataRoot, "save-import-" + Guid.NewGuid().ToString("N"));
        var backup = Path.Combine(dataRoot, "SaveBackups", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        var moved = new List<string>();
        var installed = new List<string>();
        try
        {
            foreach (var file in manifest.Files)
            {
                if (file.Name == "openrailed-save.json" || !entries.TryGetValue(file.Name, out var entry) || !entry.FullName.Equals(file.Name, StringComparison.Ordinal)) throw new InvalidDataException("A save file is missing.");
                using var input = entry.Open();
                var path = Path.Combine(stage, file.Name.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using (var output = File.Create(path))
                {
                    var buffer = new byte[81920];
                    long length = 0;
                    int count;
                    while ((count = input.Read(buffer)) > 0)
                    {
                        if ((length += count) > entry.Length || length > 67108864) throw new InvalidDataException("A save file exceeds its declared size.");
                        output.Write(buffer, 0, count);
                    }
                    if (length != entry.Length) throw new InvalidDataException("A save file is incomplete.");
                }
                using var check = File.OpenRead(path);
                if (!Convert.ToHexString(SHA256.HashData(check)).Equals(file.Sha256, StringComparison.Ordinal)) throw new InvalidDataException("A save file failed validation.");
            }
            var preferences = File.ReadAllText(Path.Combine(stage, "launcher.json"));
            using var parsed = JsonDocument.Parse(preferences);
            if (parsed.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid launcher preferences.");
            foreach (var item in parsed.RootElement.EnumerateObject())
            {
                if (item.Name == "player_name")
                {
                    if (item.Value.ValueKind != JsonValueKind.String || item.Value.GetString() is not { Length: >= 1 and <= 24 } name || OpenRailed.Networking.NetworkPolicy.CleanName(name) != name) throw new InvalidDataException("Invalid player name.");
                }
                else if (item.Name == "relay_endpoint")
                {
                    if (item.Value.ValueKind != JsonValueKind.String || item.Value.GetString() is not { Length: <= 2048 } endpoint || (endpoint.Length > 0 && !OnlineEndpointPolicy.IsValid(endpoint))) throw new InvalidDataException("Invalid online server.");
                }
                else if (item.Name is "custom_native" or "custom_shadows" or "touch_mode" or "multi_touch" or "multi_gamepad" or "multi_keyboard" or "show_fps" or "vsync" or "quality_labels_v2" or "check_updates" or "preview_updates")
                {
                    if (item.Value.ValueKind is not JsonValueKind.True and not JsonValueKind.False) throw new InvalidDataException("Invalid launcher preference type.");
                }
                else
                {
                    if (item.Value.ValueKind != JsonValueKind.Number || !item.Value.TryGetInt32(out var value)) throw new InvalidDataException("Invalid launcher preference type.");
                    var valid = item.Name switch
                    {
                        "graphics" => value is >= 0 and <= 4,
                        "custom_width" => value is >= 240 and <= 7680,
                        "custom_height" => value is >= 240 and <= 4320,
                        "custom_fps" => value is >= 15 and <= 1000,
                        "custom_quality" => value is >= 0 and <= 5,
                        "graphics_backend" => value is >= 0 and <= 2,
                        "input_mode" => value is >= 0 and <= 3,
                        "gamepad_style" => value is >= 0 and <= 1,
                        "relay_mode" => value is >= 0 and <= 1,
                        _ => false
                    };
                    if (!valid) throw new InvalidDataException("Invalid launcher preference value.");
                }
            }
            foreach (var directory in Directories)
            {
                var target = Path.Combine(dataRoot, directory);
                var staged = Path.Combine(stage, directory);
                Directory.CreateDirectory(staged);
                if (Directory.Exists(target))
                {
                    Directory.CreateDirectory(backup);
                    Directory.Move(target, Path.Combine(backup, directory));
                    moved.Add(directory);
                }
                Directory.Move(staged, target);
                installed.Add(directory);
            }
            PruneBackups(Path.Combine(dataRoot, "SaveBackups"), backup);
            return PrivatePreferences(preferences);
        }
        catch
        {
            foreach (var directory in installed) Directory.Delete(Path.Combine(dataRoot, directory), true);
            foreach (var directory in moved) Directory.Move(Path.Combine(backup, directory), Path.Combine(dataRoot, directory));
            throw;
        }
        finally { if (Directory.Exists(stage)) InstallationCleanup.DeletePrevious(stage); }
    }

    private static string PrivatePreferences(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject preferences) throw new InvalidDataException("Invalid launcher preferences.");
        preferences.Remove("relay_endpoint");
        return preferences.ToJsonString();
    }

    private static void PruneBackups(string root, string current)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            var directories = new DirectoryInfo(root).EnumerateDirectories()
                .Where(directory => Guid.TryParseExact(directory.Name, "N", out _) && (directory.Attributes & FileAttributes.ReparsePoint) == 0)
                .OrderByDescending(directory => directory.FullName.Equals(current, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(directory => directory.LastWriteTimeUtc).Skip(2).ToArray();
            foreach (var directory in directories)
            {
                try { directory.Delete(true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
