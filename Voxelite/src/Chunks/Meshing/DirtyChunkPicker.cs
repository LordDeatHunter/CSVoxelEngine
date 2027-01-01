using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Data;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Chooses which dirty chunks <see cref="ChunkMeshScheduler.ProcessDirtyChunks"/> starts building this frame: the
/// nearest ready ones, up to the frame's start budget, and owns the meshing preconditions (all six face neighbors
/// ready, the nine columns ready) the scheduler's synchronous remesh checks too. Main thread only.
/// </summary>
internal sealed class DirtyChunkPicker(ChunkManager manager)
{
    /// <summary>Holds back the repeated rebuilds of far chunks between two picks.</summary>
    internal RemeshPacer Pacer { get; } = new();

    // Reused across frames: the dirty entries eligible to mesh this frame, with the distance the budget sorts on.
    // Cleared after every pass so it holds no chunk references at rest. The packed key travels with the candidate
    // so the over-budget re-add reuses the one the scan already computed.
    private readonly List<(long key, Vector3 pos, Chunk chunk, float distSq)> _candidates = new(256);

    // What Pick hands back, reused the same way
    private readonly List<(long key, Vector3 pos, Chunk chunk)> _picked = new(64);

    /// <summary>
    /// Takes up to <paramref name="budget"/> chunks out of <paramref name="dirty"/>, nearest a focus first, whose
    /// build can start now; the list stays valid until <see cref="Clear"/> or the next call. Entries out of range or
    /// unloaded are dropped, ones in <paramref name="building"/> stay for after that build, ones still missing a face
    /// neighbor or a column are dropped until that arrival re-marks them, and ready ones past the budget go back.
    /// </summary>
    internal List<(long key, Vector3 pos, Chunk chunk)> Pick(Vector3[] foci, int budget, HashSet<long> dirty,
        ConcurrentDictionary<long, Chunk> building)
    {
        _candidates.Clear();
        _picked.Clear();

        // The hash-order scan below sees only MaxDirtyScanPerFrame entries, which after a fast flight is a random
        // slice of thousands: the chunks under the camera then waited seconds behind ones that happened to hash
        // first, and the world showed holes onto the sky. So a set the scan cannot cover is first walked from
        // every focus outward, nearest first, until the budget has its candidates.
        if (dirty.Count > StreamingConfig.MaxDirtyScanPerFrame)
            WalkNearest(foci, budget, dirty, building);
        // Then the scan below only has to evict what fell out of range
        var walkFilled = _candidates.Count >= budget;

        // The set holds thousands of entries mid-stream and every one costs several
        // dictionary probes, so the scan itself is capped: leftovers wait for the next
        // frames, which meshgen (DirtyStartBudget starts/frame, 4 concurrent builds) cannot outrun
        // anyway. Drops do not need a second visit â€” out-of-range entries are removed
        // on sight and missing-neighbor ones are re-added by QueueChunk on arrival.
        var scanned = 0;

        // Removing the current entry while enumerating is safe (HashSet.Remove does not invalidate the
        // enumerator); nothing is added until the loop is done
        foreach (var key in dirty)
        {
            if (++scanned > StreamingConfig.MaxDirtyScanPerFrame)
                break;

            ChunkKey.Unpack(key, out var cx, out var cy, out var cz);
            var pos = new Vector3(cx, cy, cz);
            var distSq = StreamingFocus.MinDistanceSquared(foci, pos);

            // Out of range of every focus â€” just drop the entry
            if (distSq > StreamingConfig.ChunkRadiusSq)
            {
                dirty.Remove(key);
                continue;
            }

            if (!walkFilled) Consider(key, pos, distSq, dirty, building);
        }

        // Only sorted when the budget actually has to choose between candidates
        if (_candidates.Count > budget)
            _candidates.Sort((a, b) => a.distSq.CompareTo(b.distSq));

        for (var i = 0; i < _candidates.Count; i++)
        {
            var (key, pos, chunk, _) = _candidates[i];
            // Everything past the budget goes back in the dirty set for next frame
            if (i < budget) _picked.Add((key, pos, chunk));
            else dirty.Add(key);
        }

        _candidates.Clear();
        return _picked;
    }

    /// <summary>Drops the last pick's chunk references.</summary>
    internal void Clear()
    {
        _candidates.Clear();
        _picked.Clear();
    }

    /// <summary>
    /// Takes the dirty entries nearest a focus as candidates, walking the load sphere's offsets closest first (the
    /// generation workers' <see cref="ChunkGenerationWorker.SortedOffsets"/>) around every focus in turn, until
    /// <paramref name="wanted"/> candidates are found or the sphere is done. Costs one set probe per offset, so it
    /// runs only while the set is larger than the capped scan can cover.
    /// </summary>
    private void WalkNearest(Vector3[] foci, int wanted, HashSet<long> dirty, ConcurrentDictionary<long, Chunk> building)
    {
        foreach (var offset in ChunkGenerationWorker.SortedOffsets)
        {
            foreach (var focus in foci)
            {
                var pos = focus + offset;
                var key = ChunkKey.Pack(pos);
                if (!dirty.Contains(key)) continue;
                Consider(key, pos, StreamingFocus.MinDistanceSquared(foci, pos), dirty, building);
            }

            if (_candidates.Count >= wanted) return;
        }
    }

    /// <summary>
    /// One in-range dirty entry: dropped when its chunk is gone, left in the set while a build for it is in flight,
    /// else claimed and, when its face neighbors and its nine columns are ready and <see cref="RemeshPacer"/> does not hold
    /// it back, added to the frame's candidates.
    /// </summary>
    private void Consider(long key, Vector3 pos, float distSq, HashSet<long> dirty,
        ConcurrentDictionary<long, Chunk> building)
    {
        if (!manager.Chunks.TryGetPacked(key, out var chunk))
        {
            dirty.Remove(key);
            return;
        }

        // A build is already in flight for this chunk. The entry stays: it was added after
        // that build took its snapshot, so the chunk has to mesh again once it finishes.
        if (building.ContainsKey(key))
            return;

        // Block data is always ready for a chunk in Chunks (QueueChunk generates before
        // inserting), but the check is cheap and keeps the contract honest
        if (!chunk.IsBlockDataReady)
            return;

        // Claim the entry and drop a chunk that is still missing a face neighbor instead
        // of retrying it every frame. QueueChunk re-dirties all six neighbors of a chunk
        // when it arrives (with its block data already generated), so the missing
        // neighbor's arrival is what wakes this chunk back up. This is what lets the dirty set reach empty at
        // rest: the rim chunks of the load sphere never get their outer neighbor until
        // the camera moves, and used to be rescanned every single frame. A chunk whose
        // streamed columns have not arrived is dropped the same way:
        // ClientChunkStreamer.ApplyColumn re-dirties the 3x3 chunk columns around every
        // column it stores, which is what wakes it. The arrival's mark reaches the set
        // through the inbox, drained before the pick or next frame, never lost to this removal.
        dirty.Remove(key);

        if (!HasAllNeighbors(pos))
            return;

        if (!HasColumnNeighborhood(chunk, (int)pos.X, (int)pos.Z))
            return;

        if (Pacer.Defers(key, chunk, distSq))
            return;

        _candidates.Add((key, pos, chunk, distSq));
    }

    /// <summary>
    /// Checks if all 6 cardinal neighbors of a chunk are loaded and have block data ready.
    /// </summary>
    internal bool HasAllNeighbors(Vector3 pos)
    {
        // Hoisted once, then six probes from ints in hand. CardinalOffsets is in the same order
        // as CardinalDirections, so the early return still fires on the same neighbor.
        var cx = MathUtils.FloorToInt(pos.X);
        var cy = MathUtils.FloorToInt(pos.Y);
        var cz = MathUtils.FloorToInt(pos.Z);
        foreach (var d in Vector3Directions.CardinalOffsets)
        {
            if (!manager.Chunks.TryGetValue(cx + d.X, cy + d.Y, cz + d.Z, out var neighbor)
                || !neighbor.IsBlockDataReady)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Whether <see cref="ChunkManager.ColumnSource"/> has the nine chunk columns around (<paramref name="cx"/>,
    /// <paramref name="cz"/>) that a build of <paramref name="chunk"/> resolves: the light volume's
    /// heights, the water surface codes and the +1 tint corners. The worldgen source always says
    /// yes, so singleplayer pays nine trivial virtual calls per dirty entry. An all-air chunk is
    /// exempt, since its build returns before it reads any column and a sky chunk at a client's
    /// rim must keep meshing at once; a fully enclosed chunk cannot be told apart without its
    /// neighbors and so waits for its columns too, which only delays <see cref="Chunk.IsMeshed"/>
    /// for <see cref="Chunk.IsShownInFull"/> at a client's load-sphere rim.
    /// </summary>
    internal bool HasColumnNeighborhood(Chunk chunk, int cx, int cz)
    {
        if (chunk.SolidCount == 0)
            return true;

        var source = manager.ColumnSource;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (!source.IsReady(cx + dx, cz + dz))
                return false;
        }
        return true;
    }
}
