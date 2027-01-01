using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// A MEASUREMENT HARNESS, not a regression guard, and opt-in: it does nothing unless
/// <c>VOXEL_RING_PROBE=1</c>. It replays what the chunk-generation workers do after a world opens: every chunk of a
/// sphere round a center, closest first (<see cref="ChunkGenerationWorker.SortedOffsets"/>), filled by
/// <see cref="StreamingConfig.MaxConcurrentBlockDataGenerations"/> threads pulling the next offset from one shared
/// counter, from cold caches (<see cref="WorldSeed.Apply"/>) on the game's seed and profile. It prints the wall time,
/// the process CPU time, the bytes allocated and a hash of every filled chunk's ids and state bytes, so a worldgen
/// change can show both that it is faster on the multi-threaded, cache-sharing in-game workload (which the
/// single-threaded <see cref="WorldgenCostProbe"/> cannot see: duplicate cache builds, lock waits) and that it left
/// the output byte-identical.
///
/// <para>Knobs: <c>VOXEL_RING_RADIUS</c> (chunks, default 8), <c>VOXEL_RING_THREADS</c> (default the game's count),
/// <c>VOXEL_RING_REPS</c> (default 3), <c>VOXEL_RING_DEPTH</c> (chunks to lower both centers by, default 0: an
/// underground ring, as a player digging or an outpost plan's probe fills it). Run it with
/// <c>VOXEL_RING_PROBE=1 dotnet test ... --no-build --filter FullyQualifiedName~RingFillProbe --logger "console;verbosity=detailed"</c>,
/// and compare before/after builds interleaved: the hash must match, the timings drift between sessions.</para>
/// </summary>
[Collection("Worldgen seed")]
[Trait("Category", "Probe")]
[Trait("Isolation", "Seed")]
public sealed class RingFillProbe
{
    private readonly ITestOutputHelper _output;

    public RingFillProbe(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    // Spawn (the player starts on the surface at the origin) and a far, never-visited spot
    private static readonly Vector3[] Centers = [new(0, 4, 0), new(311, 2, -187)];

    // The game's workers join SharedCacheBuilds; VOXEL_RING_SHARED=0 measures the threads without it
    private static readonly bool SharedBuilds = Environment.GetEnvironmentVariable("VOXEL_RING_SHARED") != "0";

    [Fact]
    public void FillRingsAroundCenters()
    {
        if (Environment.GetEnvironmentVariable("VOXEL_RING_PROBE") != "1")
        {
            _output.WriteLine("RingFillProbe: set VOXEL_RING_PROBE=1 to run it");
            return;
        }

        var radius = EnvInt("VOXEL_RING_RADIUS", 8);
        var threads = EnvInt("VOXEL_RING_THREADS", StreamingConfig.MaxConcurrentBlockDataGenerations);
        var reps = EnvInt("VOXEL_RING_REPS", 3);
        var depth = new Vector3(0, EnvInt("VOXEL_RING_DEPTH", 0), 0);
        var offsets = Array.FindAll(ChunkGenerationWorker.SortedOffsets, o => o.LengthSquared() <= radius * radius);

        try
        {
            _output.WriteLine($"RingFillProbe: radius {radius} ({offsets.Length} chunks a center), {threads} threads, " +
                              $"{Centers.Length} centers {depth.Y} chunks down, {reps} reps, tiered compilation " +
                              $"{Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default"}");
            for (var rep = 0; rep < reps; rep++)
            {
                WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                var hashes = new ulong[Centers.Length * offsets.Length];
                var cpu0 = Process.GetCurrentProcess().TotalProcessorTime;
                var bytes0 = GC.GetTotalAllocatedBytes(true);
                var gc0 = GC.CollectionCount(0);
                var t0 = Stopwatch.GetTimestamp();
                for (var c = 0; c < Centers.Length; c++)
                    FillRing(Centers[c] - depth, offsets, threads, hashes, c * offsets.Length);
                var wall = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                var cpu = (Process.GetCurrentProcess().TotalProcessorTime - cpu0).TotalMilliseconds;
                var bytes = GC.GetTotalAllocatedBytes(true) - bytes0;
                var gcs = GC.CollectionCount(0) - gc0;

                var hash = 14695981039346656037UL;
                foreach (var h in hashes)
                    hash = (hash ^ h) * 1099511628211UL;

                _output.WriteLine($"  rep {rep}: wall {wall,8:F0} ms  cpu {cpu,8:F0} ms  " +
                                  $"alloc {bytes / (1024.0 * 1024.0),8:F1} MB  gen0 {gcs,4}  " +
                                  $"{wall / hashes.Length:F3} ms/chunk wall  hash {hash:X16}");
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static void FillRing(Vector3 center, Vector3[] offsets, int threadCount, ulong[] hashes, int baseIndex)
    {
        var next = -1;
        var workers = new Thread[threadCount];
        for (var t = 0; t < threadCount; t++)
        {
            workers[t] = new Thread(() =>
            {
                if (SharedBuilds) SharedCacheBuilds.JoinOnThisThread();
                while (true)
                {
                    var i = Interlocked.Increment(ref next);
                    if (i >= offsets.Length) return;

                    var chunk = new Chunk(null!, center + offsets[i], generateBlockData: false);
                    ChunkTerrainFill.GenerateBlockData(chunk);
                    hashes[baseIndex + i] = HashOf(chunk);
                }
            });
            workers[t].Start();
        }

        foreach (var worker in workers)
            worker.Join();
    }

    private static ulong HashOf(Chunk chunk)
    {
        var hash = 14695981039346656037UL;
        foreach (var id in chunk.Storage.ToDense())
            hash = (hash ^ id) * 1099511628211UL;
        if (chunk.StateArray is { } state)
            foreach (var b in state)
                hash = (hash ^ b) * 1099511628211UL;
        return hash;
    }

    private static int EnvInt(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out var value) && value > 0 ? value : fallback;
}
