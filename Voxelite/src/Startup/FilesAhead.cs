using System;
using System.Collections.Concurrent;

namespace VoxelEngine.Startup;

/// <summary>
/// One kind of asset file, read and decoded on worker threads before its loader asks for it. The startup loaders walk
/// thousands of files one after the other, and a virus scanner makes the first open of each slow, so the game queues them
/// all as it starts (<see cref="StartupFiles"/>). Taking a file nobody queued is a plain load: the server,
/// the tools and the tests never queue any.
/// </summary>
/// <param name="load">Reads and decodes one file. Runs on any thread.</param>
/// <param name="shared">Whether a file may be taken more than once: for an immutable result only.</param>
internal sealed class FilesAhead<T>(Func<string, T> load, bool shared = false)
{
    private readonly ConcurrentDictionary<string, Lazy<T>> _queued = new(StringComparer.Ordinal);

    /// <summary>Queues a file and returns the work that loads it, which does nothing once a loader took the file.</summary>
    internal Action Queue(string path)
    {
        var file = new Lazy<T>(() => load(path));
        _queued[Key(path)] = file;
        return () =>
        {
            try
            {
                _ = file.Value;
            }
            catch (Exception)
            {
                // The Lazy throws it again at the loader that takes the file, which reports it as it always did
            }
        };
    }

    /// <summary>The file's content: what a worker made of it, waiting for one in the middle of it, or loaded here.</summary>
    internal T Take(string path)
    {
        var key = Key(path);
        var queued = shared ? _queued.TryGetValue(key, out var file) : _queued.TryRemove(key, out file);
        return queued ? file!.Value : load(path);
    }

    /// <summary>Lets go of every file nobody took.</summary>
    internal void Clear() => _queued.Clear();

    // Content names its files with forward slashes, a folder listing with the platform's
    private static string Key(string path) => path.Replace('\\', '/');
}
