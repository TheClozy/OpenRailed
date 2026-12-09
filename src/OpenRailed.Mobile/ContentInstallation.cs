using System.IO.Compression;

namespace OpenRailed.Mobile;

internal static class ContentInstallation
{
    private static readonly SemaphoreSlim InstallationGate = new(1, 1);
    public static bool IsInstalling => InstallationGate.CurrentCount == 0;
    private static readonly string[] RequiredFiles =
    [
        "files.xnb", "meshes/models.xnb", "sounds/Master Bank.bank", "sounds/Master Bank.strings.bank",
        "fonts/NotoSansCJKjp-Bold.otf", "fonts/m6x11ed.ttf"
    ];

    public static bool IsReady(string directory) => RequiredFiles.All(path => new FileInfo(Path.Combine(directory, "Content", path)) is { Exists: true, Length: > 0 });

    public static void Import(string archivePath, string destination, Action<int, int> progress, CancellationToken cancellationToken)
    {
        InstallationGate.Wait(cancellationToken);
        try
        {
            ImportCore(archivePath, destination, progress, cancellationToken);
        }
        finally
        {
            InstallationGate.Release();
        }
    }

    private static void ImportCore(string archivePath, string destination, Action<int, int> progress, CancellationToken cancellationToken)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var prefix = archive.Entries.Any(entry => entry.FullName.Replace('\\', '/') == "Content/meshes/models.xnb") ? "Content/" : string.Empty;
        var staging = destination + ".importing";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, true);
        }
        Directory.CreateDirectory(Path.Combine(staging, "Content"));
        try
        {
            var entries = archive.Entries.Where(entry => !entry.FullName.EndsWith('/') && entry.FullName.Replace('\\', '/').StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < entries.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = entries[index];
                var relative = entry.FullName.Replace('\\', '/')[prefix.Length..];
                if (relative.Split('/').Any(part => part.Length == 0 || part is "." or "..") || !names.Add(relative))
                {
                    throw new InvalidDataException("The content archive contains an invalid or duplicate path.");
                }
                var path = Path.GetFullPath(Path.Combine(staging, "Content", relative));
                var contentRoot = Path.GetFullPath(Path.Combine(staging, "Content")) + Path.DirectorySeparatorChar;
                if (!path.StartsWith(contentRoot, StringComparison.Ordinal))
                {
                    throw new InvalidDataException("The content archive contains a path outside its root.");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using (var input = entry.Open())
                using (var output = File.Create(path))
                {
                    input.CopyTo(output);
                }
                progress(index + 1, entries.Length);
            }
            if (!IsReady(staging))
            {
                throw new InvalidDataException("The archive does not contain all required files from the original Content directory.");
            }
            var previous = destination + ".previous";
            if (Directory.Exists(previous))
            {
                Directory.Delete(previous, true);
            }
            if (Directory.Exists(destination))
            {
                Directory.Move(destination, previous);
            }
            try
            {
                Directory.Move(staging, destination);
            }
            catch
            {
                if (Directory.Exists(previous))
                {
                    Directory.Move(previous, destination);
                }
                throw;
            }
            if (Directory.Exists(previous))
            {
                Directory.Delete(previous, true);
            }
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }
        }
    }
}
