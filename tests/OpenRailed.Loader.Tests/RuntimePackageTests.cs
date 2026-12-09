using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenRailed.Loader;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class RuntimePackageTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "OpenRailed.Loader.Tests", Guid.NewGuid().ToString("N"));
    private static readonly string[] Names = ["UnrailedPC.dll", "Newtonsoft.Json.dll", "UnrailedCrashDumper.exe", "K4os.Compression.LZ4.dll", "K4os.Compression.LZ4.Streams.dll", "K4os.Hash.xxHash.dll"];

    public RuntimePackageTests() => Directory.CreateDirectory(root);

    private string Package(Func<RuntimeManifest, RuntimeManifest>? change = null, string? extraName = null, bool corrupt = false)
    {
        var path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".zip");
        var data = Names.ToDictionary(name => name, name => Encoding.UTF8.GetBytes("Test payload " + name));
        var manifest = new RuntimeManifest(1, ExternalRuntimePackage.AdapterVersion, data.Select(pair => new RuntimeFile(pair.Key, Convert.ToHexString(SHA256.HashData(pair.Value)))).ToArray());
        if (change is not null) manifest = change(manifest);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var pair in data)
        {
            using var stream = archive.CreateEntry(pair.Key).Open();
            stream.Write(corrupt && pair.Key == "UnrailedPC.dll" ? new byte[] { 1, 2, 3 } : pair.Value);
        }
        using (var stream = archive.CreateEntry("runtime.json").Open()) JsonSerializer.Serialize(stream, manifest);
        if (extraName is not null)
        {
            using var stream = archive.CreateEntry(extraName).Open();
            stream.WriteByte(1);
        }
        return path;
    }

    [Fact]
    public void ValidPackageImportsAndVerifiesAllFiles()
    {
        var destination = Path.Combine(root, "installed");
        ExternalRuntimePackage.Import(Package(), destination);
        Assert.Equal(6, ExternalRuntimePackage.Validate(destination).Files.Length);
    }

    [Fact]
    public void ChecksumFailureKeepsPreviousInstallation()
    {
        var destination = Path.Combine(root, "installed");
        ExternalRuntimePackage.Import(Package(), destination);
        var previous = File.ReadAllBytes(Path.Combine(destination, "UnrailedPC.dll"));
        Assert.Throws<InvalidDataException>(() => ExternalRuntimePackage.Import(Package(corrupt: true), destination));
        Assert.Equal(previous, File.ReadAllBytes(Path.Combine(destination, "UnrailedPC.dll")));
        Assert.Equal(6, ExternalRuntimePackage.Validate(destination).Files.Length);
    }

    [Theory]
    [InlineData("../escaped.dll")]
    [InlineData("nested/UnrailedPC.dll")]
    [InlineData("unrelated.dll")]
    public void UnexpectedEntriesAreRejectedWithoutWritingOutsideDestination(string extra)
    {
        var destination = Path.Combine(root, "installed");
        Assert.Throws<InvalidDataException>(() => ExternalRuntimePackage.Import(Package(extraName: extra), destination));
        Assert.False(Directory.Exists(destination));
        Assert.False(File.Exists(Path.Combine(root, "escaped.dll")));
        Assert.Empty(Directory.GetDirectories(root));
    }

    [Fact]
    public void UnsupportedSchemaIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => ExternalRuntimePackage.Import(Package(manifest => manifest with { Schema = 9 }), Path.Combine(root, "installed")));
    }

    [Fact]
    public void UnsupportedAdapterIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => ExternalRuntimePackage.Import(Package(manifest => manifest with { AdapterVersion = "different" }), Path.Combine(root, "installed")));
    }

    [Fact]
    public void DuplicateFileDeclarationsAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => ExternalRuntimePackage.Import(Package(manifest => manifest with { Files = Enumerable.Repeat(manifest.Files[0], 6).ToArray() }), Path.Combine(root, "installed")));
    }

    [Fact]
    public void ModifiedInstalledFileIsDetected()
    {
        var destination = Path.Combine(root, "installed");
        ExternalRuntimePackage.Import(Package(), destination);
        File.AppendAllText(Path.Combine(destination, "UnrailedPC.dll"), "changed");
        Assert.Throws<InvalidDataException>(() => ExternalRuntimePackage.Validate(destination));
    }

    public void Dispose() => Directory.Delete(root, true);
}
