using OpenRailed.GameAdapter;

if (args.Length == 5 && args[0] == "verify-reuse")
{
    var root = Path.GetFullPath(args[4]);
    if (Directory.Exists(root)) throw new InvalidOperationException("Choose a new verification output directory.");
    var installation = Path.Combine(root, "Installation");
    GameInstallationArchive.Extract(args[1], Path.Combine(installation, "GameFiles"), Console.WriteLine, AvailableBytes);
    var runtime = Path.Combine(installation, "Runtime");
    Directory.CreateDirectory(runtime);
    foreach (var file in Directory.GetFiles(args[3])) File.Copy(file, Path.Combine(runtime, Path.GetFileName(file)));
    var state = Path.Combine(root, "GameState");
    Directory.CreateDirectory(state);
    var save = Path.Combine(state, "reuse-test.sav");
    File.WriteAllText(save, "preserved");
    string Hash() => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(runtime, "UnrailedPC.dll"))));
    var expected = Hash();
    var reused = false;
    var elapsed = System.Diagnostics.Stopwatch.StartNew();
    GameInstallationArchive.Import(args[1], args[2], installation, message => { Console.WriteLine(message); reused |= message == "Reusing validated game code"; }, AvailableBytes);
    elapsed.Stop();
    var passed = reused && Hash() == expected && File.ReadAllText(save) == "preserved" && GameInstallationArchive.ContentReady(Path.Combine(installation, "GameFiles"));
    File.WriteAllText(Path.Combine(root, "reuse-report.json"), System.Text.Json.JsonSerializer.Serialize(new { Passed = passed, ReusedRuntime = reused, Seconds = elapsed.Elapsed.TotalSeconds, RuntimeSha256 = Hash(), SavesPreserved = File.ReadAllText(save) == "preserved" }));
    return passed ? 0 : 1;
}

if (args.Length == 4 && args[0] == "verify-reimport")
{
    var root = Path.GetFullPath(args[3]);
    if (Directory.Exists(root)) throw new InvalidOperationException("Choose a new verification output directory.");
    Directory.CreateDirectory(root);
    var state = Path.Combine(root, "GameState", "SaveGames");
    var profiles = Path.Combine(root, "TouchProfiles");
    Directory.CreateDirectory(state);
    Directory.CreateDirectory(profiles);
    File.WriteAllBytes(Path.Combine(state, "progress.sav"), System.Security.Cryptography.RandomNumberGenerator.GetBytes(4096));
    File.WriteAllText(Path.Combine(root, "GameState", "player-appearance.json"), "{\"Touch:9\":44}");
    File.WriteAllText(Path.Combine(profiles, "profile-1.json"), "{\"SKIN NEXT\":{\"X\":0.1,\"Y\":0.2,\"Scale\":2,\"Opacity\":0.5}}");
    string Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
    var before = Directory.GetFiles(Path.Combine(root, "GameState"), "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(profiles)).ToDictionary(path => Path.GetRelativePath(root, path), Hash);
    var installation = Path.Combine(root, "Installation");
    Directory.CreateDirectory(installation);
    File.WriteAllText(Path.Combine(installation, "previous-installation.txt"), "Previous installation");
    GameInstallationArchive.Import(args[1], args[2], installation, Console.WriteLine, AvailableBytes);
    var unchanged = before.All(item => Hash(Path.Combine(root, item.Key)) == item.Value);
    var replaced = !File.Exists(Path.Combine(installation, "previous-installation.txt"));
    var contentReady = GameInstallationArchive.ContentReady(Path.Combine(installation, "GameFiles"));
    File.WriteAllText(Path.Combine(root, "reimport-report.json"), System.Text.Json.JsonSerializer.Serialize(new { Passed = unchanged && replaced && contentReady, SaveAndProfileHashesUnchanged = unchanged, PreviousInstallationReplaced = replaced, ContentReady = contentReady, PreservedFiles = before, Scope = "Successful import of a real supported installation ZIP with synthetic save, appearance and profile files outside the replaced installation." }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    return unchanged && replaced && contentReady ? 0 : 1;
}

if (args.Length != 3 && !(args.Length == 4 && args[3] == "--parallel"))
{
    Console.Error.WriteLine("Usage: OpenRailed.AdaptGame INSTALLATION_DIRECTORY COMPILER_REFERENCES RUNTIME_OUTPUT");
    return 1;
}

try
{
    GameInstallationAdapter.Adapt(args[0], args[1], args[2], Console.WriteLine, parallelCompilation: args.Length == 4);
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception);
    return 1;
}

static long AvailableBytes(string path) => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
