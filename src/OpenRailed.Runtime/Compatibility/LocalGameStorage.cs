using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using h;
using l;
using L;
using Microsoft.Xna.Framework.Graphics;

namespace OpenRailed.Runtime.Compatibility;

public sealed class LocalGameStorage : hY
{
    private readonly string root;
    private readonly Func<string, bool, Texture2D> renderText;
    private readonly Action<string> openUrl;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> writes = new(StringComparer.Ordinal);

    public bool IsActive { get; private set; } = true;

    public event Action AccountRefreshRequested;

    public LocalGameStorage(string rootDirectory, Func<string, bool, Texture2D> textRenderer, Action<string> urlLauncher = null)
    {
        root = Path.GetFullPath(rootDirectory);
        renderText = textRenderer ?? throw new ArgumentNullException(nameof(textRenderer));
        openUrl = urlLauncher;
        Directory.CreateDirectory(root);
    }

    public void A() => Directory.CreateDirectory(root);

    public Task<bool> A(string path) => Task.FromResult(File.Exists(Resolve(path)));

    public void a(string path) => Directory.CreateDirectory(Resolve(path));

    public Task<Stream> B(string path) => Task.FromResult<Stream>(new FileStream(Resolve(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

    public async Task<string> b(string path)
    {
        using var stream = await B(path);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    public void A(string path, string text)
    {
        var destination = Resolve(path);
        var gate = writes.GetOrAdd(destination, _ => new SemaphoreSlim(1, 1));
        gate.Wait();
        try
        {
            EnsureParent(destination);
            File.AppendAllText(destination, text, Encoding.UTF8);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task a(string path, string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        var destination = Resolve(path);
        var gate = writes.GetOrAdd(destination, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".writing";
        try
        {
            EnsureParent(destination);
            await File.WriteAllBytesAsync(temporary, data);
            File.Move(temporary, destination, true);
        }
        finally
        {
            CompleteWrite(temporary, gate);
        }
    }

    public string D(string path) => File.GetLastWriteTimeUtc(Resolve(path)).ToFileTimeUtc().ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string[] B(string path, string extension)
    {
        var directory = Resolve(path);
        return Directory.Exists(directory) ? Array.ConvertAll(Directory.GetFiles(directory, "*." + extension.TrimStart('.')), Path.GetFileName) : Array.Empty<string>();
    }

    public void A(string path, byte[] data, int offset, int length)
    {
        var destination = Resolve(path);
        var gate = writes.GetOrAdd(destination, _ => new SemaphoreSlim(1, 1));
        gate.Wait();
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".writing";
        try
        {
            EnsureParent(destination);
            using (var output = File.Create(temporary))
            {
                output.Write(data, offset, length);
                output.Flush(true);
            }
            File.Move(temporary, destination, true);
        }
        finally
        {
            CompleteWrite(temporary, gate);
        }
    }

    public void C(string path) => File.Delete(Resolve(path));

    public void c(string address)
    {
        if (openUrl is null)
        {
            throw new NotSupportedException("This platform has no URL launcher configured.");
        }
        openUrl(address);
    }

    public Texture2D A(string text, bool pixelFont) => string.IsNullOrEmpty(text) ? null : renderText(text, pixelFont);

    public Task<bool> A(string path, LO replay, bool force) => Task.FromResult(false);

    public Lz.Type_020007A2 A(int index, Lz.Type_020007A2 fallback) => MobileGamepadInput.Profile(index, fallback);

    public void A(int player, bool enabled, string[] labels, uint[] colors) => global::I.IF.A(player, enabled);

    public void A(bool active) => IsActive = active;

    public void a() => AccountRefreshRequested?.Invoke();

    public void A(Thread thread, ThreadPriority priority)
    {
        ArgumentNullException.ThrowIfNull(thread);
        thread.Priority = priority;
    }

    private string Resolve(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = Path.GetFullPath(Path.Combine(root, path.Replace('\\', '/')));
        if (!normalized.Equals(root, StringComparison.Ordinal)
            && !normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new IOException("The save path must remain inside the game data directory.");
        }
        return normalized;
    }

    private static void EnsureParent(string path) => Directory.CreateDirectory(Path.GetDirectoryName(path)!);

    private static void CompleteWrite(string temporary, SemaphoreSlim gate)
    {
        try
        {
            File.Delete(temporary);
        }
        finally
        {
            gate.Release();
        }
    }
}
