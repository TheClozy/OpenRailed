using System.IO.Compression;
using OpenRailed.GameAdapter;
using Xunit;

namespace OpenRailed.Loader.Tests;

public sealed class InstallationArchiveTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "OpenRailed.Installation.Tests", Guid.NewGuid().ToString("N"));
    private static readonly string[] Content = ["files.xnb", "meshes/models.xnb", "sounds/Master Bank.bank", "sounds/Master Bank.strings.bank", "fonts/NotoSansCJKjp-Bold.otf", "fonts/m6x11ed.ttf"];

    public InstallationArchiveTests() => Directory.CreateDirectory(root);

    private string Archive(string prefix = "", string? extra = null, bool content = true, bool emptyLog = false)
    {
        var path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        void Entry(string name, bool empty = false)
        {
            using var stream = archive.CreateEntry(name).Open();
            if (!empty) stream.Write(new byte[] { 1, 2, 3 });
        }
        Entry(prefix + "UnrailedGame.exe");
        if (content) foreach (var name in Content) Entry(prefix + "Content/" + name);
        if (extra is not null) Entry(extra);
        if (emptyLog) Entry(prefix + "Content/replay.log", true);
        return path;
    }

    [Theory]
    [InlineData("")]
    [InlineData("MyGame/")]
    public void ExtractsInstallationWithOptionalWrapperFolder(string prefix)
    {
        var output = Path.Combine(root, "output");
        GameInstallationArchive.Extract(Archive(prefix), output, _ => { }, availableBytes: _ => long.MaxValue);
        Assert.True(GameInstallationArchive.ContentReady(output));
        Assert.True(File.Exists(Path.Combine(output, "UnrailedGame.exe")));
    }

    [Theory]
    [InlineData("Content/../escaped.dll")]
    public void RejectsUnsafeArchivePaths(string extra)
    {
        Assert.Throws<InvalidDataException>(() => GameInstallationArchive.Extract(Archive(extra: extra), Path.Combine(root, "output"), _ => { }, availableBytes: _ => long.MaxValue));
        Assert.False(File.Exists(Path.Combine(root, "escaped.dll")));
    }

    [Fact]
    public void IgnoresUnrelatedUnsafePathsWithoutWritingThem()
    {
        var output = Path.Combine(root, "output");
        GameInstallationArchive.Extract(Archive(extra: "Unrelated//C:/unused.txt"), output, _ => { }, availableBytes: _ => long.MaxValue);
        Assert.True(GameInstallationArchive.ContentReady(output));
        Assert.False(Directory.Exists(Path.Combine(output, "Unrelated")));
    }

    [Fact]
    public void ExtractionRequiresAnExplicitStoragePolicy()
    {
        Assert.Throws<ArgumentNullException>(() => GameInstallationArchive.Extract(Archive(), Path.Combine(root, "output"), _ => { }, null!));
    }

    [Fact]
    public void CompilationWorkingSpaceIsReservedBeforeExtracting()
    {
        var output = Path.Combine(root, "output");
        Assert.Throws<IOException>(() => GameInstallationArchive.Extract(Archive(), output, _ => { }, _ => 536870912));
        Assert.Empty(Directory.GetFiles(output, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void InsufficientStorageRejectsBeforeExtractingPayloads()
    {
        var output = Path.Combine(root, "output");
        Assert.Throws<IOException>(() => GameInstallationArchive.Extract(Archive(), output, _ => { }, availableBytes: _ => 0));
        Assert.Empty(Directory.GetFiles(output, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void RejectsCaseInsensitiveDuplicateContent()
    {
        Assert.Throws<InvalidDataException>(() => GameInstallationArchive.Extract(Archive(extra: "Content/FILES.xnb"), Path.Combine(root, "output"), _ => { }, availableBytes: _ => long.MaxValue));
    }

    [Fact]
    public void RejectsAmbiguousGameExecutables()
    {
        Assert.Throws<InvalidDataException>(() => GameInstallationArchive.Extract(Archive(extra: "OtherGame/UnrailedGame.exe"), Path.Combine(root, "output"), _ => { }, availableBytes: _ => long.MaxValue));
    }

    [Fact]
    public void RequiresTheGameContentAlongsideExecutable()
    {
        Assert.Throws<InvalidDataException>(() => GameInstallationArchive.Extract(Archive(content: false), Path.Combine(root, "output"), _ => { }, availableBytes: _ => long.MaxValue));
    }

    [Fact]
    public void UnsupportedBuildLeavesInstalledGameUntouched()
    {
        var installed = Path.Combine(root, "installed");
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(installed, "keep.txt"), "Existing game");
        Assert.Throws<InvalidDataException>(() => GameInstallationArchive.Import(Archive(), root, installed, _ => { }, availableBytes: _ => long.MaxValue));
        Assert.Equal("Existing game", File.ReadAllText(Path.Combine(installed, "keep.txt")));
        Assert.Single(Directory.GetDirectories(root));
    }

    [Fact]
    public void CancellationLeavesInstalledGameUntouched()
    {
        var installed = Path.Combine(root, "installed");
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(installed, "keep.txt"), "Existing game");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => GameInstallationArchive.Import(Archive(), root, installed, _ => { }, availableBytes: _ => long.MaxValue, cancellationToken: cancellation.Token));
        Assert.Equal("Existing game", File.ReadAllText(Path.Combine(installed, "keep.txt")));
        Assert.Single(Directory.GetDirectories(root));
    }

    [Fact]
    public void ExistingNonemptyExtractionTargetIsPreserved()
    {
        var output = Path.Combine(root, "output");
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "keep.txt"), "Existing files");
        Assert.Throws<IOException>(() => GameInstallationArchive.Extract(Archive(), output, _ => { }, availableBytes: _ => long.MaxValue));
        Assert.Equal("Existing files", File.ReadAllText(Path.Combine(output, "keep.txt")));
    }

    [Fact]
    public void AllowsEmptyOptionalLogFiles()
    {
        var output = Path.Combine(root, "output");
        GameInstallationArchive.Extract(Archive(emptyLog: true), output, _ => { }, availableBytes: _ => long.MaxValue);
        Assert.Equal(0, new FileInfo(Path.Combine(output, "Content", "replay.log")).Length);
        Assert.True(GameInstallationArchive.ContentReady(output));
    }

    public void Dispose() => Directory.Delete(root, true);
}
