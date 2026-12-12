using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation;

namespace VoxelEngine.Interaction;

/// <summary>
/// Keeps the chunks a fell cleared on the standing tree's mesh until the falling copy can be drawn
/// (<see cref="TopplingTree.IsMeshReady"/>, its mesh built on a worker by <see cref="TopplingTree.StartMesh"/>), then
/// rebuilds them in the same update, so no frame shows the tree missing or doubled. The chunks are held in the mesh
/// scheduler (<see cref="ChunkManager.HoldRemesh"/>), so nothing else that dirties them in between (a light change, a
/// neighbor's edit, a multiplayer client's cell updates) swaps their mesh early either. The cells themselves are gone
/// at once (raycasts, physics, the wire); only the drawing waits, and never longer than
/// <see cref="SimulationConfig.TreeFellRemeshHoldSeconds"/>.
/// A multiplayer client gets a fell as two messages, the cells and then the fell (the server sends a pump's cells
/// first), so a chunk whose tree cell the server removed is held for <see cref="SimulationConfig.TreeFellCellGraceSeconds"/>
/// on its own (<see cref="HoldForFell"/>), and a fell that arrives in time takes the hold over; one that arrived
/// first already holds the chunk when its cells come. Main thread only.
/// </summary>
internal sealed class FellRemesh(ChunkManager chunkManager)
{
    private sealed class FellHold(TopplingTree tree, HashSet<Vector3> chunks, Vector3 feller)
    {
        public TopplingTree Tree { get; } = tree;
        public HashSet<Vector3> Chunks { get; } = chunks;
        public Vector3 Feller { get; } = feller;
        public float Left { get; set; } = SimulationConfig.TreeFellRemeshHoldSeconds;
    }

    private readonly List<FellHold> _fells = [];
    // Chunks held for a fell message that has not come yet, with the seconds they still wait
    private readonly Dictionary<Vector3, float> _unclaimed = [];
    private readonly List<Vector3> _expired = [];

    /// <summary>Remeshes <paramref name="chunks"/> now if <paramref name="tree"/> can already be drawn (a tree that is
    /// never drawn, on a dedicated server), else holds them until it can (<see cref="Update"/>), taking over any
    /// <see cref="HoldForFell"/> hold on them.</summary>
    internal void After(TopplingTree tree, HashSet<Vector3> chunks, Vector3 feller)
    {
        if (tree.IsMeshReady)
        {
            Remesh(chunks, feller);
            return;
        }

        foreach (var chunkPos in chunks)
        {
            chunkManager.HoldRemesh(chunkPos);
            if (_unclaimed.Remove(chunkPos))
                chunkManager.ReleaseRemesh(chunkPos);
        }
        _fells.Add(new FellHold(tree, chunks, feller));
    }

    /// <summary>A multiplayer client's cell update removed a tree cell in <paramref name="chunkPos"/>: holds the chunk
    /// for the fell message that may follow, unless a fell already holds it.</summary>
    internal void HoldForFell(Vector3 chunkPos)
    {
        if (_unclaimed.ContainsKey(chunkPos) || _fells.Any(fell => fell.Chunks.Contains(chunkPos)))
            return;
        chunkManager.HoldRemesh(chunkPos);
        _unclaimed[chunkPos] = SimulationConfig.TreeFellCellGraceSeconds;
    }

    /// <summary>Remeshes the chunks of every fell whose tree has taken in its mesh (after
    /// <see cref="TopplingTree.PollMeshes"/> this update), is gone from <paramref name="live"/> or ran out of time,
    /// and lets go of the client holds no fell claimed in time.</summary>
    internal void Update(List<TopplingTree> live, float deltaTime)
    {
        for (var i = _fells.Count - 1; i >= 0; i--)
        {
            var fell = _fells[i];
            fell.Left -= deltaTime;
            if (!fell.Tree.IsMeshReady && live.Contains(fell.Tree) && fell.Left > 0f) continue;
            foreach (var chunkPos in fell.Chunks)
                chunkManager.ReleaseRemesh(chunkPos);
            Remesh(fell.Chunks, fell.Feller);
            _fells.RemoveAt(i);
        }

        if (_unclaimed.Count == 0) return;
        _expired.Clear();
        foreach (var (chunkPos, left) in _unclaimed)
        {
            if (left - deltaTime <= 0f) _expired.Add(chunkPos);
            else _unclaimed[chunkPos] = left - deltaTime;
        }
        // The cell updates already marked these dirty; the release lets that rebuild run
        foreach (var chunkPos in _expired)
        {
            _unclaimed.Remove(chunkPos);
            chunkManager.ReleaseRemesh(chunkPos);
        }
    }

    private void Remesh(HashSet<Vector3> chunks, Vector3 feller)
    {
        foreach (var chunkPos in chunks)
        {
            if (chunkManager.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(chunkManager);
        }

        // The falling copy shows at once, so the chunks that lost cells rebuild now too (nearest
        // first, capped against a hitch): left to the dirty queue behind every light-radius
        // neighbor, the standing tree stayed drawn beside its falling copy for seconds.
        foreach (var chunkPos in chunks
                     .OrderBy(c => Vector3.DistanceSquared((c + new Vector3(0.5f)) * Chunk.Size, feller))
                     .Take(SimulationConfig.TreeFellSyncRemeshChunks))
            chunkManager.ImmediateRemesh(chunkPos);
    }
}
