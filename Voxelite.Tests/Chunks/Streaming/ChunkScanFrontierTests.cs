using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks.Streaming;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Streaming;

/// <summary>
/// Pins <see cref="ChunkScanFrontier"/>, the shared resume point the four chunk-generation workers
/// use instead of restarting the ~17k-entry sorted-offset scan on every call (PERF_TODO C3).
///
/// <para>The oracle is <see cref="Reference"/>: the pre-change full scan, re-expressed verbatim.
/// Every equivalence fact asserts the frontier's answer against it, over the real
/// <see cref="ChunkGenerationWorker.SortedOffsets"/> array. The needed-set is a
/// <see cref="ConcurrentDictionary{TKey,TValue}"/> of claimed positions with
/// <c>needs = p =&gt; !claimed.ContainsKey(p)</c> - a faithful stand-in for
/// <see cref="ChunkManager.NeedsChunk"/> (itself two dictionary probes) that runs in milliseconds
/// instead of generating real world data.</para>
///
/// <para><b>What the concurrency facts prove, and what they do not.</b> They demonstrate the absence
/// of the races they happen to exercise, on this machine, under this scheduler, for this number of
/// iterations. They are not a proof that the design is race-free: that argument is the invariant
/// written on <see cref="ChunkScanFrontier"/> itself, and these facts are a check on it, not a
/// substitute for it. A genuinely racy variant that simply never interleaves badly here would pass
/// them.</para>
///
/// <para><b>Two threads returning the same position is expected and benign</b>, so no fact asserts
/// that returns are distinct. The frontier is an optimization over a scan, not a work queue;
/// duplicate hand-outs are deduped downstream by <c>QueueChunk</c>'s
/// <c>_queuedChunkPositions.TryAdd</c> (ChunkManager.cs:574), exactly as they were before this
/// change, when four threads independently scanning the same list routinely picked the same chunk.
/// The concurrency facts therefore assert coverage (every offset ends up claimed exactly once, by
/// somebody) rather than any particular assignment of offsets to threads.</para>
/// </summary>
public sealed class ChunkScanFrontierTests
{
    private static readonly Vector3[] Offsets = ChunkGenerationWorker.SortedOffsets;

    private static ChunkScanFrontier NewFrontier() => new(Offsets);

    /// <summary>
    /// The pre-C3 scan, verbatim: walk the closest-first offsets from the center and return the
    /// first needed position. This is the behavior the frontier must reproduce.
    /// </summary>
    private static Vector3? Reference(Vector3 center, Func<Vector3, bool> isNeeded)
    {
        foreach (var offset in Offsets)
        {
            var pos = center + offset;
            if (isNeeded(pos))
                return pos;
        }

        return null;
    }

    /// <summary>
    /// The equivalence fact: over a long single-threaded run that fills a world, moves the camera
    /// center and frees already-claimed positions (bumping the removal version as
    /// UnloadDistantChunks does), the frontier's answer equals the full scan's answer on every
    /// single call. Phase A fills from an empty world; phase B settles the world completely and then
    /// frees one position at a random index at a time, which is what produces the null answers the
    /// guard requires - 2000 rounds of pure filling would never exhaust a 17k-offset sphere.
    /// </summary>
    [Fact]
    public void FrontierReturnsExactlyWhatAFullScanWouldReturn()
    {
        var claimed = new ConcurrentDictionary<Vector3, byte>();
        Func<Vector3, bool> needs = p => !claimed.ContainsKey(p);
        var frontier = NewFrontier();
        var rng = new Random(20260912);

        // Far enough apart that the three centers' offset spheres cannot overlap.
        var centers = new[] { Vector3.Zero, new Vector3(1000f, 0f, 0f), new Vector3(2000f, 0f, 0f) };
        var centerIndex = 0;
        var center = centers[0];
        var version = 0;
        var claimedOrder = new List<Vector3>();
        var sawHit = false;
        var sawNull = false;

        void Round()
        {
            var expected = Reference(center, needs);
            var actual = frontier.FindNext(center, version, needs);
            Assert.Equal(expected, actual);

            if (actual.HasValue)
            {
                sawHit = true;
                if (claimed.TryAdd(actual.Value, 0))
                    claimedOrder.Add(actual.Value);
            }
            else
            {
                sawNull = true;
            }
        }

        for (var round = 0; round < 2000; round++)
        {
            Round();

            if ((round + 1) % 150 == 0)
            {
                centerIndex = (centerIndex + 1) % centers.Length;
                center = centers[centerIndex];
            }

            if ((round + 1) % 300 == 0 && claimedOrder.Count > 0)
            {
                var victim = claimedOrder[rng.Next(claimedOrder.Count)];
                if (claimed.TryRemove(victim, out _))
                {
                    claimedOrder.Remove(victim);
                    // The bump lands after the removal, the ordering UnloadDistantChunks uses.
                    version++;
                }
            }
        }

        // Phase B: settle the world around the current center, then free one position at a time.
        foreach (var offset in Offsets)
            claimed.TryAdd(center + offset, 0);

        for (var i = 0; i < 200; i++)
        {
            Round();

            var victim = center + Offsets[rng.Next(Offsets.Length)];
            if (claimed.TryRemove(victim, out _))
                version++;

            Round();
        }

        Assert.True(sawHit, "no round ever returned a position; the fact would be vacuous");
        Assert.True(sawNull, "no round ever returned null; the converged path was never exercised");
    }

    /// <summary>
    /// The starvation case the round exists to rule out, under load: with four threads hammering a
    /// settled frontier, a driver repeatedly frees a position well BEHIND the published index and
    /// bumps the version afterwards (the ordering UnloadDistantChunks uses). Every freed position
    /// must be picked up again. A cursor that only moves forward, or one that trusted its prefix
    /// across a removal, would leave entries outstanding here until the deadline.
    /// </summary>
    [Fact]
    public void AChunkFreedBehindTheFrontierIsStillPickedUpUnderLoad()
    {
        var claimed = new ConcurrentDictionary<Vector3, byte>();
        Func<Vector3, bool> needs = p => !claimed.ContainsKey(p);
        var frontier = NewFrontier();
        var center = new Vector3(-60f, 4f, 17f);
        foreach (var offset in Offsets)
            claimed.TryAdd(center + offset, 0);

        var version = 40;
        var running = true;
        var reclaims = 0;
        var outstanding = new ConcurrentDictionary<Vector3, byte>();
        const int deadlineMs = 30_000;

        var workers = new Thread[4];
        for (var t = 0; t < workers.Length; t++)
        {
            workers[t] = new Thread(() =>
            {
                while (Volatile.Read(ref running))
                {
                    var pos = frontier.FindNext(center, Volatile.Read(ref version), needs);
                    if (pos is null)
                    {
                        Thread.Yield();
                        continue;
                    }

                    if (claimed.TryAdd(pos.Value, 0) && outstanding.TryRemove(pos.Value, out _))
                        Interlocked.Increment(ref reclaims);
                }
            })
            {
                IsBackground = true,
                Name = $"FrontierFreeStress-{t}"
            };
            workers[t].Start();
        }

        var rng = new Random(4242);
        var freedCount = 0;
        for (var i = 0; i < 100; i++)
        {
            // Low index: comfortably behind the frontier, which sits at the end of the list.
            var victim = center + Offsets[rng.Next(200)];

            // Marked outstanding BEFORE it becomes needed, so a worker cannot claim it back in the
            // window between the removal and the bookkeeping and leave a phantom entry behind.
            outstanding[victim] = 0;
            if (claimed.TryRemove(victim, out _))
            {
                freedCount++;
                Interlocked.Increment(ref version);
            }
            else
            {
                outstanding.TryRemove(victim, out _);
            }

            Thread.Sleep(1);
        }

        var clock = Stopwatch.StartNew();
        while (!outstanding.IsEmpty && clock.ElapsedMilliseconds < deadlineMs)
            Thread.Sleep(1);

        Volatile.Write(ref running, false);
        foreach (var worker in workers)
            worker.Join();

        Assert.True(freedCount > 0, "nothing was ever freed; the fact would be vacuous");
        Assert.True(outstanding.IsEmpty,
            $"{outstanding.Count} freed position(s) were never picked up again within {deadlineMs} ms");
        Assert.Equal(freedCount, reclaims);
    }
}
