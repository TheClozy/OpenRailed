using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class FmodSdkInspector
{
    public static int Inspect(string sdkDirectory, string importReport, string outputPath)
    {
        var root = Path.GetFullPath(sdkDirectory);
        var failures = new List<string>();
        var libraries = new List<object>();
        using var imports = JsonDocument.Parse(File.ReadAllText(importReport));
        foreach (var library in new[] { (Name: "libfmod", Path: "api/core/lib/arm64-v8a/libfmod.so"), (Name: "libfmodstudio", Path: "api/studio/lib/arm64-v8a/libfmodstudio.so") })
        {
            var path = Path.Combine(root, library.Path);
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 64 || bytes[4] != 2 || bytes[5] != 1 || BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(18)) != 183)
            {
                failures.Add($"Not an ARM64 ELF64 library: {library.Path}");
                continue;
            }
            var exports = GetExports(bytes);
            var required = imports.RootElement.EnumerateArray().First(entry => entry.GetProperty("Library").GetString() == library.Name)
                .GetProperty("EntryPoints").EnumerateArray().Select(entry => entry.GetString()!).ToArray();
            var missing = required.Where(name => !exports.Contains(name)).ToArray();
            failures.AddRange(missing.Select(name => $"Missing {library.Name} export: {name}"));
            var dependencies = AndroidPackageInspector.GetDependencies(bytes);
            if (dependencies.Any(name => name is "libc.so.6" or "libm.so.6" or "libpthread.so.0"))
            {
                failures.Add($"The library targets desktop Linux: {library.Path}");
            }
            libraries.Add(new
            {
                library.Path,
                Sha256 = Convert.ToHexString(SHA256.HashData(bytes)),
                RequiredExports = required.Length,
                MissingExports = missing,
                Dependencies = dependencies
            });
        }
        using (var jar = ZipFile.OpenRead(Path.Combine(root, "api/core/lib/fmod.jar")))
        {
            if (jar.GetEntry("org/fmod/FMOD.class") is null)
            {
                failures.Add("The FMOD Java component is missing from fmod.jar.");
            }
        }
        var header = File.ReadAllText(Path.Combine(root, "api/core/inc/fmod_common.h"));
        var version = Regex.Match(header, @"\bFMOD_VERSION\s+(0x[0-9a-fA-F]+)").Groups[1].Value;
        if (version.Length == 0 || Convert.ToUInt32(version[2..], 16) != 0x00020002)
        {
            failures.Add($"The SDK version does not match the original game: {version}");
        }
        var report = new { SdkDirectory = root, HeaderVersion = version, Libraries = libraries, Passed = failures.Count == 0, Failures = failures };
        File.WriteAllText(Path.GetFullPath(outputPath), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"FMOD SDK checks: {libraries.Count} ARM64 libraries; failures: {failures.Count}");
        return report.Passed ? 0 : 1;
    }

    private static HashSet<string> GetExports(byte[] bytes)
    {
        var table = checked((int)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(40)));
        var entrySize = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(58));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(60));
        var result = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < count; index++)
        {
            var section = checked(table + index * entrySize);
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(section + 4)) != 11)
            {
                continue;
            }
            var offset = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(section + 24));
            var size = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(section + 32));
            var symbolSize = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(section + 56));
            var stringIndex = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(section + 40));
            var stringSection = checked(table + (int)stringIndex * entrySize);
            var strings = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(stringSection + 24));
            for (var position = offset; symbolSize > 0 && position + symbolSize <= offset + size; position += symbolSize)
            {
                var symbol = checked((int)position);
                if (BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(symbol + 6)) == 0)
                {
                    continue;
                }
                var nameOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(symbol));
                var start = checked((int)(strings + nameOffset));
                var end = Array.IndexOf(bytes, (byte)0, start);
                if (end > start)
                {
                    result.Add(Encoding.UTF8.GetString(bytes, start, end - start));
                }
            }
        }
        return result;
    }
}
