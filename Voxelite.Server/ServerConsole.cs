using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace VoxelEngine.Server;

/// <summary>
/// The lines an admin types in the server's terminal while it runs: read on a background thread, so waiting for one
/// never holds the server up, and handed out on the main thread, where commands run. A closed or missing input (a
/// service) just yields no lines.
/// </summary>
internal sealed class ServerConsole(TextReader input)
{
    private readonly ConcurrentQueue<string> _lines = new();

    /// <summary>Starts reading; the thread never keeps the process alive.</summary>
    internal void Start() => new Thread(Read) { IsBackground = true, Name = "server-stdin" }.Start();

    /// <summary>Main thread: hands every line typed since the last call to <paramref name="run"/>, in order.</summary>
    internal void Drain(Action<string> run)
    {
        while (_lines.TryDequeue(out var line))
            run(line);
    }

    /// <summary>Reads until the input ends.</summary>
    internal void Read()
    {
        try
        {
            while (input.ReadLine() is { } line)
                _lines.Enqueue(line);
        }
        catch (IOException)
        {
        }
    }
}
