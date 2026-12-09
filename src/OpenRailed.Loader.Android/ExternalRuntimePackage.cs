using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace OpenRailed.Loader;

public sealed record RuntimeFile(string Name, string Sha256);
public sealed record RuntimeManifest(int Schema, string AdapterVersion, RuntimeFile[] Files);

public static class ExternalRuntimePackage
{
    public const string AdapterVersion = "mobile-runtime-v11";
    private static readonly HashSet<string> AllowedFiles = new(StringComparer.Ordinal)
    {
        "UnrailedPC.dll", "Newtonsoft.Json.dll", "UnrailedCrashDumper.exe",
        "K4os.Compression.LZ4.dll", "K4os.Compression.LZ4.Streams.dll", "K4os.Hash.xxHash.dll"
    };

    public static RuntimeManifest Validate(string directory)
    {
        var manifestPath = Path.Combine(directory, "runtime.json");
        if (new FileInfo(manifestPath) is not { Exists: true, Length: > 0 and < 32768 }) throw new InvalidDataException("The game code package manifest is missing or invalid.");
        var manifest = JsonSerializer.Deserialize<RuntimeManifest>(File.ReadAllText(manifestPath))
            ?? throw new InvalidDataException("The game code package manifest is empty.");
        if (manifest.Schema != 1 || manifest.AdapterVersion != AdapterVersion || manifest.Files is null || manifest.Files.Length != AllowedFiles.Count)
            throw new InvalidDataException("Import your game installation ZIP again to update its mobile compatibility code.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in manifest.Files)
        {
            if (file is null || !AllowedFiles.Contains(file.Name) || !names.Add(file.Name) || file.Sha256 is null || file.Sha256.Length != 64)
                throw new InvalidDataException("The game code package contains an invalid file declaration.");
            var path = Path.Combine(directory, file.Name);
            if (new FileInfo(path) is not { Exists: true, Length: > 0 and <= 16777216 }) throw new InvalidDataException($"The game code file is missing or too large: {file.Name}");
            using var input = File.OpenRead(path);
            if (!Convert.ToHexString(SHA256.HashData(input)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The game code file checksum does not match: {file.Name}");
        }
        return manifest;
    }

    public static void Import(string archivePath, string destination)
    {
        var staging = destination + ".importing-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        try
        {
            using var archive = ZipFile.OpenRead(archivePath);
            if (archive.Entries.Count != AllowedFiles.Count + 1) throw new InvalidDataException("The game code package has an unexpected file count.");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName;
                if ((!AllowedFiles.Contains(name) && name != "runtime.json") || !names.Add(name) || entry.Length <= 0 || entry.Length > 16777216)
                    throw new InvalidDataException("The game code package contains an invalid entry.");
                using var input = entry.Open();
                using var output = File.Create(Path.Combine(staging, name));
                input.CopyTo(output);
                if (output.Length != entry.Length) throw new InvalidDataException("The game code package entry length is invalid.");
            }
            Validate(staging);
            var previous = destination + ".previous-" + Guid.NewGuid().ToString("N");
            var hadPrevious = Directory.Exists(destination);
            if (hadPrevious) Directory.Move(destination, previous);
            try
            {
                Directory.Move(staging, destination);
            }
            catch
            {
                if (hadPrevious) Directory.Move(previous, destination);
                throw;
            }
            if (hadPrevious) Directory.Delete(previous, true);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }
}
