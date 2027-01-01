using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace VoxelEngine.Core;

/// <summary>
/// Opt-in timeline recorder: with <c>VOXEL_TRACE=&lt;path&gt;</c> set, every
/// <see cref="FrameProfiler"/> section on the main thread and every <see cref="Zone"/> on any
/// thread (chunk generation, mesh builds, LOD region builds) is kept as one complete event, and
/// <see cref="Flush"/> writes them as a Chrome trace JSON (open it in https://ui.perfetto.dev or
/// chrome://tracing). Unlike the once-a-second snapshot it keeps each call, so a section that is
/// one 8 ms call reads differently from one that is 400 calls of 20 µs, and a hitch shows which
/// sections and which worker builds overlapped it. Off (the default) it costs one static bool test.
/// </summary>
public static class TraceRecorder
{
    private readonly record struct TraceEvent(string Name, long Start, long Duration);

    private sealed class ThreadBuffer(int threadId, string threadName)
    {
        public readonly int ThreadId = threadId;
        public readonly string ThreadName = threadName;
        public readonly List<TraceEvent> Events = new(1 << 14);
    }

    // Bounds the recording at a few hundred MB of JSON however long the run is
    private const int MaxEventsPerThread = 4_000_000;

    private static readonly string? Path = Environment.GetEnvironmentVariable("VOXEL_TRACE");
    private static readonly List<ThreadBuffer> Buffers = [];
    private static readonly Lock BuffersLock = new();
    private static readonly long Origin = Stopwatch.GetTimestamp();

    [ThreadStatic] private static ThreadBuffer? _buffer;

    /// <summary>True when <c>VOXEL_TRACE</c> names an output file.</summary>
    public static readonly bool Enabled = !string.IsNullOrWhiteSpace(Path);

    /// <summary>Records one finished span on the calling thread. No-op when disabled.</summary>
    public static void Record(string name, long startTicks, long endTicks)
    {
        if (!Enabled) return;
        var buffer = _buffer ??= Register();
        if (buffer.Events.Count >= MaxEventsPerThread) return;
        buffer.Events.Add(new TraceEvent(name, startTicks, endTicks - startTicks));
    }

    /// <summary>
    /// A span on any thread, closed by <c>Dispose</c>: <c>using var _ = TraceRecorder.Zone("mesh");</c>.
    /// The name must be a literal or otherwise long-lived string; nothing is allocated per zone.
    /// </summary>
    public static ZoneScope Zone(string name) => new(name, Enabled ? Stopwatch.GetTimestamp() : 0);

    /// <summary>The span <see cref="Zone"/> opens.</summary>
    public readonly struct ZoneScope(string name, long start) : IDisposable
    {
        public void Dispose()
        {
            if (start != 0) Record(name, start, Stopwatch.GetTimestamp());
        }
    }

    private static ThreadBuffer Register()
    {
        var thread = Thread.CurrentThread;
        var buffer = new ThreadBuffer(thread.ManagedThreadId, thread.Name ?? $"thread {thread.ManagedThreadId}");
        lock (BuffersLock) Buffers.Add(buffer);
        return buffer;
    }

    /// <summary>
    /// Writes everything recorded so far to the <c>VOXEL_TRACE</c> path. Call once at shutdown. The game calls it
    /// before its worker threads have stopped, so each buffer is read by index up to the count it had when its turn
    /// came: a worker still appending only grows the list past that count, where nothing is read, instead of
    /// failing the enumeration and losing the whole trace.
    /// </summary>
    public static void Flush()
    {
        if (!Enabled) return;
        var usPerTick = 1_000_000.0 / Stopwatch.Frequency;
        var mainId = Environment.CurrentManagedThreadId;
        using var writer = new StreamWriter(Path!, false, new UTF8Encoding(false), 1 << 20);
        writer.Write("{\"displayTimeUnit\":\"ms\",\"traceEvents\":[");
        var first = true;
        lock (BuffersLock)
        {
            foreach (var buffer in Buffers)
            {
                var name = buffer.ThreadId == mainId ? "main" : buffer.ThreadName;
                Separate(writer, ref first);
                writer.Write($"{{\"name\":\"thread_name\",\"ph\":\"M\",\"pid\":1,\"tid\":{buffer.ThreadId},\"args\":{{\"name\":\"{name}\"}}}}");
                var events = buffer.Events;
                var count = events.Count;
                for (var i = 0; i < count; i++)
                {
                    var e = events[i];
                    Separate(writer, ref first);
                    writer.Write(string.Create(CultureInfo.InvariantCulture,
                        $"{{\"name\":\"{e.Name}\",\"ph\":\"X\",\"pid\":1,\"tid\":{buffer.ThreadId},\"ts\":{(e.Start - Origin) * usPerTick:F1},\"dur\":{e.Duration * usPerTick:F1}}}"));
                }
            }
        }

        writer.Write("]}");
        Log.WriteLine($"Trace written to {Path}");
    }

    private static void Separate(StreamWriter writer, ref bool first)
    {
        if (!first) writer.Write(",\n");
        first = false;
    }
}
