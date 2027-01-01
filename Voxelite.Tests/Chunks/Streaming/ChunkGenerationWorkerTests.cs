using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks.Streaming;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Streaming;

/// <summary>
/// End-to-end cover for the chunk-generation scan after PERF_TODO C3 replaced its per-call full
/// walk of <see cref="ChunkGenerationWorker.SortedOffsets"/> with a resume from the shared
/// <c>ChunkScanFrontier</c>s (one per streaming focus). These facts run against the real
/// <see cref="ChunkManager.NeedsChunk"/> and a real <see cref="StreamingFocus"/>; the worker is
/// constructed but <see cref="ChunkGenerationWorker.Start"/> is never called (bar the stop fact), so
/// no thread exists and the facts drive <c>FindClosestNeededChunk</c> directly.
///
/// <para><c>ChunkManager.QueueChunk</c> is deliberately NOT driven: it runs real worldgen
/// synchronously, which would turn a 400-round equivalence sweep into a several-minute terrain
/// build for no extra coverage. The claim it makes is simulated instead by inserting a
/// <c>new Chunk(null!, pos, generateBlockData: false)</c> straight into <see cref="ChunkManager.Chunks"/>,
/// which is exactly and only what <see cref="ChunkManager.NeedsChunk"/> reads (it is
/// <c>!Chunks.ContainsKey(pos) &amp;&amp; !_queuedChunkPositions.ContainsKey(pos)</c>).</para>
///
/// <para>What is covered here is the CHOICE the worker makes - that the frontier hands back the same
/// position the pre-C3 full scan would have - plus the closest-first ordering property that choice
/// rests on. The threading argument itself lives on <c>ChunkScanFrontier</c> and is checked by
/// <c>ChunkScanFrontierTests</c>, not here.</para>
/// </summary>
public sealed class ChunkGenerationWorkerTests
{
    public ChunkGenerationWorkerTests() => TestContent.EnsureLoaded();

    /// <summary>
    /// <see cref="ChunkGenerationWorker.Stop"/> joins every thread it started, so once it
    /// returns true nothing generates any more (the precondition a world-seed swap needs), and
    /// the worker can be started and stopped again. The focus sits far above the terrain, so
    /// every chunk the pool claims takes the above-terrain early return and the run stays cheap.
    /// </summary>
    [Fact]
    public void StopJoinsEveryWorkerThread()
    {
        var manager = new ChunkManager(null!);
        var focus = new StreamingFocus();
        focus.SetEye(new Vector3(0f, 1e6f, 0f));
        var worker = new ChunkGenerationWorker(manager, focus);

        for (var round = 0; round < 2; round++)
        {
            var loadedBefore = manager.LoadedChunkCount;
            worker.Start();
            Assert.True(WaitUntil(() => manager.LoadedChunkCount > loadedBefore),
                $"round {round}: the pool never generated a chunk");

            Assert.True(worker.Stop(), $"round {round}: a worker outlived its join");
            Assert.False(worker.AnyThreadAlive);

            // Joined means quiet: nothing may still be adding chunks after Stop returned.
            var loadedAfterStop = manager.LoadedChunkCount;
            Thread.Sleep(50);
            Assert.Equal(loadedAfterStop, manager.LoadedChunkCount);
        }
    }

    private static bool WaitUntil(Func<bool> done, int timeoutMs = 15000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (done()) return true;
            Thread.Sleep(1);
        }
        return done();
    }
}
