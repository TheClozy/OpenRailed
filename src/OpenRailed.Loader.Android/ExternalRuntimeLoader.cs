using System.Reflection;
using System.Runtime.Loader;

namespace OpenRailed.Loader;

internal static class ExternalRuntimeLoader
{
    private static readonly object gate = new();
    private static Dictionary<string, byte[]> images = new(StringComparer.OrdinalIgnoreCase);
    public static bool Loaded { get; private set; }

    public static void Load(string directory)
    {
        lock (gate)
        {
            if (Loaded) return;
            var manifest = ExternalRuntimePackage.Validate(directory);
            var snapshot = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in manifest.Files)
            {
                var bytes = File.ReadAllBytes(Path.Combine(directory, entry.Name));
                if (!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The game code package changed while loading.");
                snapshot.Add(Path.GetFileNameWithoutExtension(entry.Name), bytes);
            }
            images = snapshot;
            AssemblyLoadContext.Default.Resolving += Resolve;
            try
            {
                using var stream = new MemoryStream(images["UnrailedPC"], false);
                var game = AssemblyLoadContext.Default.LoadFromStream(stream);
                if (game.GetName().Name != "UnrailedPC") throw new InvalidDataException("The game code assembly identity is invalid.");
                Loaded = true;
                global::Android.Util.Log.Info("OpenRailedLoader", "External game assembly loaded; game implementation is supplied outside the APK.");
            }
            catch
            {
                AssemblyLoadContext.Default.Resolving -= Resolve;
                images.Clear();
                throw;
            }
        }
    }

    private static Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
    {
        if (name.Name is null || !images.TryGetValue(name.Name, out var bytes)) return null;
        using var stream = new MemoryStream(bytes, false);
        return context.LoadFromStream(stream);
    }
}
