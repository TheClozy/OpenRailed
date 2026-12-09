using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using OpenRailed.Loader;

namespace OpenRailed.GameAdapter;

public static class GameInstallationAdapter
{
    public const string SupportedExecutableSha256 = "473ABEEAADE2E16379EEDD383B75D625B3D3E8CA3C6368F3CA177744346FF09C";
    public static readonly IReadOnlyDictionary<string, string> SupportedExecutables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [SupportedExecutableSha256] = "Unrailed! PC (Steam)"
    };
    private static readonly string[] Dependencies = ["Newtonsoft.Json.dll", "UnrailedCrashDumper.exe", "K4os.Compression.LZ4.dll", "K4os.Compression.LZ4.Streams.dll", "K4os.Hash.xxHash.dll"];

    public static void Adapt(string installationDirectory, string referenceDirectory, string runtimeDirectory, Action<string> progress, CancellationToken cancellationToken = default, bool parallelCompilation = false)
    {
        var input = Path.GetFullPath(installationDirectory);
        var output = Path.GetFullPath(runtimeDirectory);
        if (output.Equals(input, StringComparison.OrdinalIgnoreCase) || output.StartsWith(input + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Adapted files must be written outside the selected installation.");
        progress("Checking game installation");
        cancellationToken.ThrowIfCancellationRequested();
        ValidateInstallation(input);
        var executable = Path.Combine(input, "UnrailedGame.exe");
        var work = output + ".preparing-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(work);
        try
        {
            var legacyReferences = Path.Combine(referenceDirectory, "LegacyProfile");
            var source = SourceRecovery.Recover(executable, work, [legacyReferences, Path.Combine(legacyReferences, "Facades"), referenceDirectory], progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            progress("Building Android compatible game code");
            var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
            var trees = new List<SyntaxTree>();
            using (var sourceStream = File.OpenRead(source))
            {
                trees.Add(CSharpSyntaxTree.ParseText(SourceText.From(sourceStream, Encoding.UTF8, canBeEmbedded: false), parseOptions, "Game.cs", cancellationToken));
            }
            trees.Add(CSharpSyntaxTree.ParseText("[assembly: System.Reflection.AssemblyVersion(\"1.0.0.0\")]", parseOptions, "Version.cs", Encoding.UTF8, cancellationToken));
            var adapterAssembly = typeof(GameInstallationAdapter).Assembly;
            foreach (var name in adapterAssembly.GetManifestResourceNames().Where(name => name.StartsWith("OpenRailed.Compiler.", StringComparison.Ordinal)))
            {
                using var stream = adapterAssembly.GetManifestResourceStream(name)!;
                using var reader = new StreamReader(stream);
                trees.Add(CSharpSyntaxTree.ParseText(reader.ReadToEnd(), parseOptions, name, Encoding.UTF8, cancellationToken));
            }
            var references = Directory.EnumerateFiles(referenceDirectory, "*.dll").Select(path => MetadataReference.CreateFromFile(path))
                .Concat(Dependencies.Where(name => name == "Newtonsoft.Json.dll" || name == "UnrailedCrashDumper.exe").Select(name => MetadataReference.CreateFromFile(Path.Combine(input, name)))).ToArray();
            var compilation = CSharpCompilation.Create("UnrailedPC", trees, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release, allowUnsafe: true, deterministic: true, concurrentBuild: parallelCompilation));
            var runtime = Path.Combine(work, "Runtime");
            Directory.CreateDirectory(runtime);
            using (var outputStream = File.Create(Path.Combine(runtime, "UnrailedPC.dll")))
            {
                var emitted = compilation.Emit(outputStream, cancellationToken: cancellationToken);
                if (!emitted.Success)
                {
                    var errors = emitted.Diagnostics.Where(item => item.Severity == DiagnosticSeverity.Error).ToArray();
                    File.Copy(source, output + ".failed-source.cs", true);
                    File.WriteAllLines(output + ".compilation-errors.txt", errors.Select(item => item.ToString()));
                    throw new InvalidDataException($"Game adaptation failed with {errors.Length} compilation errors. {string.Join("\n", errors.Take(8))}");
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var name in Dependencies) File.Copy(Path.Combine(input, name), Path.Combine(runtime, name));
            var manifest = new RuntimeManifest(1, ExternalRuntimePackage.AdapterVersion,
                Directory.EnumerateFiles(runtime).Select(path => new RuntimeFile(Path.GetFileName(path), Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))).ToArray());
            File.WriteAllText(Path.Combine(runtime, "runtime.json"), JsonSerializer.Serialize(manifest));
            ExternalRuntimePackage.Validate(runtime);
            cancellationToken.ThrowIfCancellationRequested();
            progress("Installing adapted game code");
            var previous = output + ".previous-" + Guid.NewGuid().ToString("N");
            var existed = Directory.Exists(output);
            if (existed) Directory.Move(output, previous);
            try
            {
                Directory.Move(runtime, output);
            }
            catch
            {
                if (existed) Directory.Move(previous, output);
                throw;
            }
            if (existed) InstallationCleanup.DeletePrevious(previous);
            progress("Game code prepared successfully");
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
        }
    }

    internal static void ValidateInstallation(string input)
    {
        using (var stream = File.OpenRead(Path.Combine(input, "UnrailedGame.exe")))
        {
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            if (!SupportedExecutables.ContainsKey(hash))
                throw new InvalidDataException($"This game build is not supported yet (SHA-256: {hash[..12]}…). The installed game has not been changed.");
        }
        foreach (var name in Dependencies.Append("FNA.dll"))
            if (new FileInfo(Path.Combine(input, name)) is not { Exists: true, Length: > 0 and <= 16777216 })
                throw new InvalidDataException($"A required game installation file is missing: {name}");
    }
}
