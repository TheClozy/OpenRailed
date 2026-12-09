using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;

namespace OpenRailed.Runtime.Compatibility;

public static class PortableContent
{
    private static string gameRoot;
    private static Dictionary<string, string> paths = new(StringComparer.OrdinalIgnoreCase);

    public static void Configure(string rootDirectory)
    {
        var root = Path.GetFullPath(rootDirectory);
        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "Content"), "*", SearchOption.AllDirectories))
        {
            index.Add(Path.GetRelativePath(root, file).Replace('\\', '/'), file);
        }
        paths = index;
        gameRoot = root;
    }

    public static Stream OpenStream(string name)
    {
        if (gameRoot is null)
        {
            return TitleContainer.OpenStream(name);
        }
        var path = Path.GetFullPath(Path.IsPathRooted(name) ? name : Path.Combine(gameRoot, name.Replace('\\', '/')));
        if (!path.StartsWith(gameRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new IOException("The content path must remain inside the selected game directory.");
        }
        var relative = Path.GetRelativePath(gameRoot, path).Replace('\\', '/');
        return File.OpenRead(paths.TryGetValue(relative, out var actualPath) ? actualPath : path);
    }
}
