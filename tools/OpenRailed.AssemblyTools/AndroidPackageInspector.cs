using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

internal static class AndroidPackageInspector
{
    public static int Inspect(string apkPath, string outputPath, bool preflight)
    {
        using var archive = ZipFile.OpenRead(Path.GetFullPath(apkPath));
        var failures = new List<string>();
        var libraries = new List<object>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var incompatiblePageSizes = new List<string>();
        var originalAssemblyPresent = false;
        var fmodJavaPresent = false;
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith(".dex", StringComparison.Ordinal))
            {
                fmodJavaPresent |= Encoding.Latin1.GetString(ReadEntry(entry)).Contains("Lorg/fmod/FMOD;", StringComparison.Ordinal);
            }
            originalAssemblyPresent |= entry.FullName.EndsWith("/lib_UnrailedPC.dll.so", StringComparison.Ordinal)
                || entry.FullName.EndsWith("/UnrailedPC.dll", StringComparison.Ordinal)
                || (entry.FullName == "lib/arm64-v8a/libassemblies.arm64-v8a.blob.so"
                    && Encoding.Latin1.GetString(ReadEntry(entry)).Contains("UnrailedPC", StringComparison.Ordinal));
            if (!entry.FullName.StartsWith("lib/", StringComparison.Ordinal) || !entry.FullName.EndsWith(".so", StringComparison.Ordinal))
            {
                continue;
            }
            if (!names.Add(entry.FullName))
            {
                failures.Add($"Duplicate native library: {entry.FullName}");
            }
            var bytes = ReadEntry(entry);
            if (bytes.Length < 64 || !bytes.AsSpan(0, 4).SequenceEqual(new byte[] { 127, 69, 76, 70 }) || bytes[4] != 2 || bytes[5] != 1)
            {
                failures.Add($"Invalid ELF64 library: {entry.FullName}");
                continue;
            }
            var machine = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(18));
            if (machine != 183 || !entry.FullName.StartsWith("lib/arm64-v8a/", StringComparison.Ordinal))
            {
                failures.Add($"Unexpected native architecture: {entry.FullName} ({machine})");
            }
            var dependencies = GetDependencies(bytes);
            var programTable = checked((int)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(32)));
            var programEntrySize = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(54));
            var programCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(56));
            var supports16KbPages = true;
            for (var index = 0; index < programCount; index++)
            {
                var offset = checked(programTable + index * programEntrySize);
                if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)) == 1
                    && (BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset + 48)) < 16384
                        || BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset + 8)) % 16384
                            != BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset + 16)) % 16384))
                {
                    supports16KbPages = false;
                }
            }
            if (!supports16KbPages)
            {
                incompatiblePageSizes.Add(entry.FullName);
            }
            foreach (var dependency in dependencies)
            {
                if (dependency is "libc.so.6" or "libm.so.6" or "libdl.so.2" or "libpthread.so.0"
                    || dependency.StartsWith("ld-linux", StringComparison.Ordinal))
                {
                    failures.Add($"Desktop Linux dependency in {entry.FullName}: {dependency}");
                }
            }
            libraries.Add(new { Path = entry.FullName, ElfMachine = machine, Dependencies = dependencies, ElfLoadAlignment16KbVerified = supports16KbPages });
        }
        if (!originalAssemblyPresent)
        {
            failures.Add("The original game assembly is not embedded in the APK.");
        }
        var missingAudio = new[] { "lib/arm64-v8a/libfmod.so", "lib/arm64-v8a/libfmodstudio.so" }.Where(path => !names.Contains(path)).ToArray();
        if (!preflight && (missingAudio.Length > 0 || !fmodJavaPresent))
        {
            failures.Add("The FMOD Android native libraries or Java component are missing.");
        }
        var report = new
        {
            Apk = Path.GetFullPath(apkPath),
            OriginalAssemblyEmbedded = originalAssemblyPresent,
            NativeLibraries = libraries,
            ElfLoadAlignment16KbVerified = incompatiblePageSizes.Count == 0,
            LibrariesRequiring4KbPages = incompatiblePageSizes,
            FmodJavaPresent = fmodJavaPresent,
            MissingAudioLibraries = missingAudio,
            PackageChecksPassed = failures.Count == 0,
            ReadyForDeviceTest = failures.Count == 0 && missingAudio.Length == 0 && fmodJavaPresent,
            DeviceVerified = false,
            OnlineMultiplayerImplemented = false,
            PortComplete = false,
            Failures = failures
        };
        File.WriteAllText(Path.GetFullPath(outputPath), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Native package checks: {libraries.Count} libraries; failures: {failures.Count}; missing audio libraries: {missingAudio.Length}");
        return failures.Count == 0 ? 0 : 1;
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    internal static string[] GetDependencies(byte[] bytes)
    {
        var table = checked((int)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(32)));
        var entrySize = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(54));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(56));
        var segments = new List<(uint Type, ulong Offset, ulong Address, ulong Size)>();
        for (var index = 0; index < count; index++)
        {
            var offset = checked(table + index * entrySize);
            segments.Add((BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)),
                BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset + 8)),
                BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset + 16)),
                BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset + 32))));
        }
        var dynamic = segments.FirstOrDefault(segment => segment.Type == 2);
        if (dynamic.Size == 0)
        {
            return Array.Empty<string>();
        }
        var offsets = new List<ulong>();
        ulong stringsAddress = 0;
        for (var position = dynamic.Offset; position + 16 <= dynamic.Offset + dynamic.Size; position += 16)
        {
            var offset = checked((int)position);
            var tag = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset));
            var value = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset + 8));
            if (tag == 0) break;
            if (tag == 1) offsets.Add(value);
            if (tag == 5) stringsAddress = value;
        }
        if (offsets.Count == 0)
        {
            return Array.Empty<string>();
        }
        var load = segments.First(segment => segment.Type == 1 && stringsAddress >= segment.Address && stringsAddress < segment.Address + segment.Size);
        var stringOffset = load.Offset + stringsAddress - load.Address;
        return offsets.Select(offset =>
        {
            var start = checked((int)(stringOffset + offset));
            var end = Array.IndexOf(bytes, (byte)0, start);
            return Encoding.UTF8.GetString(bytes, start, end - start);
        }).ToArray();
    }
}
