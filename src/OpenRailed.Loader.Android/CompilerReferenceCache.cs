using System.IO.Compression;

namespace OpenRailed.Loader;

internal static class CompilerReferenceCache
{
    public static string Prepare(global::Android.Content.Context context, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(context.NoBackupFilesDir!.AbsolutePath, "CompilerReferences-v1");
        if (File.Exists(Path.Combine(directory, "ready"))) return directory;
        Directory.CreateDirectory(directory);
        var temporaryZip = Path.Combine(context.CacheDir!.AbsolutePath, "compiler-references-tmp-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using (var input = context.Assets!.Open("CompilerReferences.zip"))
            using (var output = File.Create(temporaryZip))
            {
                input.CopyTo(output);
            }
            using var archive = ZipFile.OpenRead(temporaryZip);
            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = Path.GetFullPath(Path.Combine(directory, entry.FullName));
                if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidDataException("A compiler reference path is invalid.");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var source = entry.Open();
                using var output = File.Create(path);
                source.CopyTo(output);
            }
        }
        finally
        {
            if (File.Exists(temporaryZip)) File.Delete(temporaryZip);
        }
        File.WriteAllText(Path.Combine(directory, "ready"), "1");
        return directory;
    }
}
