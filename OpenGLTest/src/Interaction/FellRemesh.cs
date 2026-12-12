using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation;

namespace VoxelEngine.Interaction;

/// <summary>
/// Rebuilds the chunks a fell cleared (<see cref="BlockEditor"/>'s FellWood) only once the falling copy can be drawn.
/// The falling tree's mesh is built on a worker (<see cref="TopplingTree.StartMesh"/>); remeshing the chunks at
/// once would leave a frame or more with neither the standing tree nor the falling one on screen, so the standing
/// tree stays drawn from the chunks' old meshes until <see cref="TopplingTree.IsMeshReady"/>, and both swap in the
/// same update. The cells themselves are gone at once (raycasts, physics, the wire); only the drawing waits.
/// Main thread only.
/// </summary>
internal sealed class FellRemesh(ChunkManager chunkManager)
{
    private readonly List<(TopplingTree Tree, HashSet<Vector3> Chunks, Vector3 Feller)> _pending = [];

    /// <summary>Remeshes <paramref name="chunks"/> now if <paramref name="tree"/> can already be drawn (a tree that is
    /// never drawn, on a dedicated server), else once it can (<see cref="Update"/>).</summary>
    internal void After(TopplingTree tree, HashSet<Vector3> chunks, Vector3 feller)
    {
        if (tree.IsMeshReady)
            Remesh(chunks, feller);
        else
            _pending.Add((tree, chunks, feller));
    }

    /// <summary>Remeshes the chunks of every fell whose tree has taken in its mesh (after
    /// <see cref="TopplingTree.PollMeshes"/> this update) or is gone from <paramref name="live"/>.</summary>
    internal void Update(List<TopplingTree> live)
    {
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var (tree, chunks, feller) = _pending[i];
            if (!tree.IsMeshReady && live.Contains(tree)) continue;
            Remesh(chunks, feller);
            _pending.RemoveAt(i);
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
