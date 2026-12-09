using System.IO.Compression;
using System.Security.Cryptography;
using OpenRailed.Loader;

namespace OpenRailed.GameAdapter;

public static class GameInstallationArchive
{
    private static readonly HashSet<string> InstallationFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "UnrailedGame.exe", "FNA.dll", "Newtonsoft.Json.dll", "UnrailedCrashDumper.exe",
        "K4os.Compression.LZ4.dll", "K4os.Compression.LZ4.Streams.dll", "K4os.Hash.xxHash.dll",
        "System.Buffers.dll", "System.Memory.dll", "System.Runtime.CompilerServices.Unsafe.dll",
        "System.Runtime.dll", "System.Runtime.InteropServices.RuntimeInformation.dll"
    };
    private static readonly string[] RequiredContent = ["files.xnb", "meshes/models.xnb", "sounds/Master Bank.bank", "sounds/Master Bank.strings.bank", "fonts/NotoSansCJKjp-Bold.otf", "fonts/m6x11ed.ttf"];

    public static bool ContentReady(string root) => RequiredContent.All(name => new FileInfo(Path.Combine(root, "Content", name)) is { Exists: true, Length: > 0 });

    public static void Extract(string archivePath, string destination, Action<string> progress, Func<string, long> availableBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(availableBytes);
        using var archive = ZipFile.OpenRead(archivePath);
        if (archive.Entries.Count is 0 or > 20000) throw new InvalidDataException("The selected installation archive has an unsupported file count.");
        var executableEntries = archive.Entries.Where(entry => entry.FullName.Replace('\\', '/').Split('/').Last().Equals("UnrailedGame.exe", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (executableEntries.Length != 1) throw new InvalidDataException("Select an installation ZIP containing exactly one UnrailedGame.exe and its Content folder.");
        var executableName = executableEntries[0].FullName.Replace('\\', '/');
        var prefix = executableName[..(executableName.LastIndexOf('/') + 1)];
        if (Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any()) throw new IOException("The temporary installation directory is not empty.");
        Directory.CreateDirectory(destination);
        var requiredBytes = archive.Entries.Where(entry => Relevant(entry.FullName.Replace('\\', '/'), prefix)).Sum(entry => entry.Length);
        if (requiredBytes < 0 || requiredBytes > 2147483648) throw new InvalidDataException("The installation exceeds its size limit.");
        var available = availableBytes(destination);
        if (available < requiredBytes + 1073741824) throw new IOException("Not enough free storage. Free space for the installation and at least 1 GB of working space, then retry.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        var completed = 0;
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = entry.FullName.Replace('\\', '/');
            if (!Relevant(name, prefix)) continue;
            var parts = name.TrimEnd('/').Split('/');
            if (parts.Any(part => part.Length == 0 || part is "." or ".." || part.Contains(':')) || name.StartsWith('/'))
                throw new InvalidDataException("The installation archive contains an unsafe path.");
            if (name.EndsWith('/') || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var relative = name[prefix.Length..];
            string outputName;
            if (relative.StartsWith("Content/", StringComparison.OrdinalIgnoreCase)) outputName = "Content/" + relative[8..];
            else if (InstallationFiles.TryGetValue(relative, out var canonical)) outputName = canonical;
            else continue;
            if (!names.Add(outputName) || entry.Length < 0 || entry.Length > 1073741824 || (total += entry.Length) > 2147483648)
                throw new InvalidDataException("The installation archive contains duplicate, empty or oversized files.");
            var path = Path.GetFullPath(Path.Combine(destination, outputName));
            if (!path.StartsWith(Path.GetFullPath(destination) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("The installation archive contains a path outside its destination.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input = entry.Open();
            using var output = File.Create(path);
            var buffer = new byte[81920];
            long written = 0;
            int count;
            while ((count = input.Read(buffer)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                written += count;
                if (written > entry.Length) throw new InvalidDataException("An installation file exceeds its declared size.");
                output.Write(buffer, 0, count);
            }
            if (written != entry.Length) throw new InvalidDataException("An installation file is incomplete.");
            completed++;
            progress($"Copying installation files: {completed}");
        }
        if (!ContentReady(destination)) throw new InvalidDataException("The selected installation does not contain all required game content.");
    }

    public static void Import(string archivePath, string compilerReferences, string destination, Action<string> progress, Func<string, long> availableBytes, CancellationToken cancellationToken = default, bool parallelCompilation = false)
    {
        var staging = Path.GetFullPath(destination) + ".installing-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        try
        {
            var gameFiles = Path.Combine(staging, "GameFiles");
            Extract(archivePath, gameFiles, progress, availableBytes, cancellationToken);
            if (!ReusePreparedRuntime(destination, gameFiles, Path.Combine(staging, "Runtime"), progress, cancellationToken))
                GameInstallationAdapter.Adapt(gameFiles, compilerReferences, Path.Combine(staging, "Runtime"), progress, cancellationToken, parallelCompilation);
            cancellationToken.ThrowIfCancellationRequested();
            var previous = destination + ".previous-" + Guid.NewGuid().ToString("N");
            var existed = Directory.Exists(destination);
            if (existed) Directory.Move(destination, previous);
            try
            {
                Directory.Move(staging, destination);
            }
            catch
            {
                if (existed) Directory.Move(previous, destination);
                throw;
            }
            if (existed) InstallationCleanup.DeletePrevious(previous);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    private static bool Relevant(string name, string prefix)
    {
        if (name.EndsWith('/') || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var relative = name[prefix.Length..];
        return relative.StartsWith("Content/", StringComparison.OrdinalIgnoreCase) || InstallationFiles.Contains(relative);
    }

    private static bool ReusePreparedRuntime(string installation, string gameFiles, string runtime, Action<string> progress, CancellationToken cancellationToken)
    {
        var previousRuntime = Path.Combine(installation, "Runtime");
        var previousFiles = Path.Combine(installation, "GameFiles");
        if (!Directory.Exists(previousFiles) || !File.Exists(Path.Combine(previousRuntime, "runtime.json"))) return false;
        try { ExternalRuntimePackage.Validate(previousRuntime); }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.Text.Json.JsonException) { return false; }
        GameInstallationAdapter.ValidateInstallation(gameFiles);
        progress("Checking previously prepared game code");
        foreach (var name in InstallationFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = Path.Combine(gameFiles, name);
            var previous = Path.Combine(previousFiles, name);
            if (File.Exists(current) != File.Exists(previous)) return false;
            if (!File.Exists(current)) continue;
            using var currentStream = File.OpenRead(current);
            using var previousStream = File.OpenRead(previous);
            if (currentStream.Length != previousStream.Length || !SHA256.HashData(currentStream).AsSpan().SequenceEqual(SHA256.HashData(previousStream))) return false;
        }
        progress("Reusing validated game code");
        Directory.CreateDirectory(runtime);
        foreach (var file in Directory.EnumerateFiles(previousRuntime))
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Copy(file, Path.Combine(runtime, Path.GetFileName(file)));
        }
        ExternalRuntimePackage.Validate(runtime);
        return true;
    }
}
