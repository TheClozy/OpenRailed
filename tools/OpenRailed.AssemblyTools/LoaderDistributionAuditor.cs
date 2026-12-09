using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mono.Cecil;

internal static class LoaderDistributionAuditor
{
    public static int Run(string apk, string gameApi, string installation, string content, string report)
    {
        using var original = ModuleDefinition.ReadModule(gameApi);
        var originalTypes = original.GetTypes().Select(t => t.FullName)
            .Where(n => !n.StartsWith("<") && !n.StartsWith("OpenRailed.Runtime.Compatibility.") && n.Contains('.')).ToHashSet();
        var independentSharedTypes = originalTypes.Where(name => name == "OpenRailed.Networking.NetworkPolicy" || name.StartsWith("OpenRailed.Networking.NetworkPolicy/", StringComparison.Ordinal)).ToArray();
        originalTypes.ExceptWith(independentSharedTypes);
        var fingerprints = Directory.EnumerateFiles(installation, "*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories)).Append(gameApi)
            .GroupBy(p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))))
            .ToDictionary(g => g.Key, g => g.ToArray());
        var images = new List<object>();
        var resources = new List<object>();
        var matches = new List<object>();
        var violations = new List<string>();
        var sdkPlaceholders = new List<object>();
        var scanned = 0;
        void Scan(string name, byte[] bytes, int depth)
        {
            scanned++;
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            if (bytes.Length > 0 && fingerprints.TryGetValue(hash, out var sources))
            {
                matches.Add(new { Entry = name, Sources = sources, Sha256 = hash });
                violations.Add("Original installation byte match: " + name);
            }
            if (depth > 5) throw new InvalidDataException("Nested archive limit exceeded: " + name);
            if (bytes.Length > 4 && bytes[0] == 'P' && bytes[1] == 'K' && bytes[2] == 3 && bytes[3] == 4)
            {
                using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
                foreach (var entry in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
                {
                    using var stream = entry.Open();
                    using var buffer = new MemoryStream();
                    stream.CopyTo(buffer);
                    Scan(name + "!" + entry.FullName, buffer.ToArray(), depth + 1);
                }
            }
            if (bytes.Length > 64 && bytes[0] == 127 && bytes[1] == 'E' && bytes[2] == 'L' && bytes[3] == 'F' && bytes[4] == 2)
            {
                var offset = checked((int)BitConverter.ToUInt64(bytes, 40));
                var stride = BitConverter.ToUInt16(bytes, 58);
                var count = BitConverter.ToUInt16(bytes, 60);
                var strings = offset + BitConverter.ToUInt16(bytes, 62) * stride;
                var stringOffset = checked((int)BitConverter.ToUInt64(bytes, strings + 24));
                for (var i = 0; i < count; i++)
                {
                    var section = offset + i * stride;
                    var start = checked(stringOffset + (int)BitConverter.ToUInt32(bytes, section));
                    var end = Array.IndexOf(bytes, (byte)0, start);
                    if (Encoding.UTF8.GetString(bytes, start, end - start) != "payload") continue;
                    var dataOffset = checked((int)BitConverter.ToUInt64(bytes, section + 24));
                    var length = checked((int)BitConverter.ToUInt64(bytes, section + 32));
                    Scan(name + "!payload", bytes.AsSpan(dataOffset, length).ToArray(), depth + 1);
                }
            }
            if (bytes.Length < 2 || bytes[0] != 'M' || bytes[1] != 'Z') return;
            ModuleDefinition decoded;
            try { decoded = ModuleDefinition.ReadModule(new MemoryStream(bytes)); }
            catch (BadImageFormatException error)
            {
                var marker = "!LegacyProfile/";
                var index = name.IndexOf(marker, StringComparison.Ordinal);
                if (index < 0) throw new InvalidDataException("Unreadable PE image: " + name, error);
                var relative = name[(index + marker.Length)..];
                var sdkPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages", "microsoft.netframework.referenceassemblies.net452", "1.0.3", "build", ".NETFramework", "v4.5.2", relative);
                if (!File.Exists(sdkPath) || !SHA256.HashData(File.ReadAllBytes(sdkPath)).SequenceEqual(SHA256.HashData(bytes))) throw new InvalidDataException("Unverified SDK image: " + name, error);
                sdkPlaceholders.Add(new { Entry = name, VerifiedSdkSource = sdkPath, Sha256 = hash });
                return;
            }
            using var module = decoded;
            var types = module.GetTypes().Select(t => t.FullName).ToArray();
            var collisions = types.Where(originalTypes.Contains).ToArray();
            if (collisions.Length > 0) violations.Add("Original implementation types: " + name);
            var identity = module.Assembly?.Name.Name ?? module.Name;
            images.Add(new { Entry = name, Assembly = identity, TypeCount = types.Length, OriginalTypeMatches = collisions, References = module.AssemblyReferences.Select(r => r.Name).ToArray() });
            if (identity is "UnrailedPC" or "UnrailedCrashDumper") violations.Add("Original assembly identity: " + name);
            foreach (var resource in module.Resources.OfType<EmbeddedResource>())
            {
                var data = resource.GetResourceData();
                resources.Add(new { Assembly = name, resource.Name, Length = data.Length, Sha256 = Convert.ToHexString(SHA256.HashData(data)) });
                Scan(name + "!" + resource.Name, data, depth + 1);
            }
        }
        Scan(Path.GetFileName(apk), File.ReadAllBytes(apk), 0);
        File.WriteAllText(report, JsonSerializer.Serialize(new
        {
            Apk = Path.GetFullPath(apk), ApkSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(apk))),
            Passed = violations.Count == 0, ScannedPayloads = scanned, OriginalFingerprints = fingerprints.Count,
            OriginalTypeIdentities = originalTypes.Count, IndependentSharedTypeExclusions = independentSharedTypes, ManagedImages = images, EmbeddedResources = resources,
            ExactInstallationMatches = matches, VerifiedSdkPlaceholderImages = sdkPlaceholders, Violations = violations,
            Scope = "Recursive APK, nested ZIP, ELF managed payload and embedded resource inspection against the supplied original installation fingerprints and game implementation type identities. API references and independently supplied third-party SDKs are expected. This is not a license clearance or an audit of the entire workspace."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Audit: {scanned} payloads, {images.Count} managed images, {resources.Count} resources, {violations.Count} findings.");
        return violations.Count == 0 ? 0 : 1;
    }
}
