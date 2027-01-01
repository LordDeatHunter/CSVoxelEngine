using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation;

namespace VoxelEngine.Interaction;

/// <summary>
/// Swaps a felled tree's standing picture for its falling copy in one update, so no frame shows the tree missing or
/// doubled. The chunks the fell cleared stay on the mesh they show (<see cref="ChunkManager.HoldRemesh"/>) while the
/// mesh workers build the copy (<see cref="TopplingTree.StartMesh"/>) and the chunks without the tree
/// (<see cref="ChunkManager.RemeshHeld"/>); once all of them are in, the copy's meshes are taken in and every chunk
/// shows its new mesh. Fells that share a chunk swap together, since that chunk's new mesh lacks both trees. The cells
/// themselves are gone at once (raycasts, physics, the wire); only the drawing waits. A chunk still
/// not built <see cref="SimulationConfig.TreeFellRemeshHoldSeconds"/> after the copy no longer holds it back: the copy is
/// shown beside it.
/// A multiplayer client gets a fell as two messages, the cells and then the fell (the server sends a pump's cells
/// first), so a chunk whose tree cell the server removed is held for <see cref="SimulationConfig.TreeFellCellGraceSeconds"/>
/// on its own (<see cref="HoldForFell"/>), and a fell that arrives in time takes the hold over; one that arrived
/// first holds the chunks and waits for its cells. Main thread only.
/// </summary>
internal sealed class FellRemesh(ChunkManager chunkManager)
{
    /// <summary>One falling tree of a swap.</summary>
    private sealed class Fell(TopplingTree tree, TreeFell fell)
    {
        private readonly HashSet<Vector3> _cells = [.. fell.Blocks.Select(block => block.Cell), .. CutCells(fell)];

        public TopplingTree Tree { get; } = tree;

        /// <summary>The felled blocks this side's cells still hold.</summary>
        public List<TopplingTree.FellBlock> Standing { get; } = [.. fell.Blocks];

        public bool Took(Vector3 cell) => _cells.Contains(cell);
    }

    /// <summary>The fells that show together and every chunk they hold; no two swaps share a chunk.</summary>
    private sealed class Swap
    {
        public List<Fell> Fells { get; } = [];
        public HashSet<Vector3> Chunks { get; } = [];
        /// <summary>Seconds the built copies still wait for a late chunk.</summary>
        public float Left { get; set; } = SimulationConfig.TreeFellRemeshHoldSeconds;
        /// <summary>Whether the chunks' builds without every fell of the swap were asked for.</summary>
        public bool IsBuilding { get; set; }
    }

    private readonly List<Swap> _swaps = [];
    // Chunks held for a fell message that has not come yet, with the seconds they still wait
    private readonly Dictionary<Vector3, float> _unclaimed = [];
    private readonly List<Vector3> _expired = [];
    // Seconds the wood the server last removed may still turn out to be a fell's
    private float _unclaimedWoodLeft;

    /// <summary>Holds <paramref name="chunks"/>, the ones <paramref name="fell"/> cleared, until <paramref name="tree"/>
    /// can be drawn in its place (<see cref="Update"/>), taking over any <see cref="HoldForFell"/> hold on them. A tree
    /// that is never drawn (on a dedicated server) only queues their rebuild.</summary>
    internal void After(TopplingTree tree, in TreeFell fell, HashSet<Vector3> chunks)
    {
        if (tree.IsMeshReady)
        {
            MarkDirty(chunks);
            return;
        }

        foreach (var cell in CutCells(fell))
            chunks.Add(VoxelCoords.ChunkPosOf(cell));

        var swap = new Swap();
        for (var i = _swaps.Count - 1; i >= 0; i--)
        {
            var other = _swaps[i];
            if (!other.Chunks.Overlaps(chunks)) continue;
            swap.Fells.AddRange(other.Fells);
            swap.Chunks.UnionWith(other.Chunks);
            swap.Left = MathF.Min(swap.Left, other.Left);
            _swaps.RemoveAt(i);
        }

        foreach (var chunkPos in chunks)
        {
            if (swap.Chunks.Add(chunkPos)) chunkManager.HoldRemesh(chunkPos);
            if (_unclaimed.Remove(chunkPos)) chunkManager.ReleaseRemesh(chunkPos);
        }
        swap.Fells.Add(new Fell(tree, fell));
        _swaps.Add(swap);
    }

    /// <summary>A multiplayer client's cell update removed the tree cell <paramref name="cell"/>
    /// (<paramref name="isWood"/>, or a leaf): holds its chunk for the fell message that may follow, unless the cell is
    /// one a fell already here took.</summary>
    internal void HoldForFell(Vector3 cell, bool isWood)
    {
        if (_swaps.Any(swap => swap.Fells.Any(fell => fell.Took(cell)))) return;
        if (isWood) _unclaimedWoodLeft = SimulationConfig.TreeFellCellGraceSeconds;
        var chunkPos = VoxelCoords.ChunkPosOf(cell);
        if (!_unclaimed.TryAdd(chunkPos, SimulationConfig.TreeFellCellGraceSeconds)) return;
        chunkManager.HoldRemesh(chunkPos);
    }

    /// <summary>Starts the chunk builds of every fell whose cells are gone, shows the swaps that are complete or out of
    /// time, and lets go of the client holds no fell claimed in time. Once an update, after the finished chunk meshes
    /// were taken in and before the frame draws.</summary>
    internal void Update(float deltaTime)
    {
        _unclaimedWoodLeft -= deltaTime;
        for (var i = _swaps.Count - 1; i >= 0; i--)
        {
            var swap = _swaps[i];
            if (!swap.IsBuilding) TryBuild(swap);
            // Never without the copies, however late: the standing trees stay drawn until then
            if (!swap.Fells.TrueForAll(fell => fell.Tree.IsMeshBuilt)) continue;
            swap.Left -= deltaTime;
            if (swap.Left > 0f && !AreChunksReady(swap)) continue;
            Show(swap);
            _swaps.RemoveAt(i);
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

    // Asks for the chunks without the trees once all their cells are gone here (a client's may still be on their way)
    private void TryBuild(Swap swap)
    {
        foreach (var fell in swap.Fells)
        {
            fell.Standing.RemoveAll(block =>
                chunkManager.GetBlockGlobal((int)block.Cell.X, (int)block.Cell.Y, (int)block.Cell.Z) != block.Id);
            if (fell.Standing.Count > 0) return;
        }

        swap.IsBuilding = true;
        // The light around them changes too; the held chunks' own marks are covered by the builds asked for next
        MarkDirty(swap.Chunks);
        foreach (var chunkPos in swap.Chunks)
            chunkManager.RemeshHeld(chunkPos);
    }

    private bool AreChunksReady(Swap swap)
    {
        if (!swap.IsBuilding) return false;
        // The new meshes may lack a tree whose fell message is still to come: it joins this swap when it does
        if (_unclaimedWoodLeft > 0f && swap.Chunks.Any(_unclaimed.ContainsKey)) return false;
        return swap.Chunks.All(chunkManager.IsHeldMeshBuilt);
    }

    private void Show(Swap swap)
    {
        foreach (var fell in swap.Fells)
            fell.Tree.PollMeshes();
        foreach (var chunkPos in swap.Chunks)
        {
            chunkManager.ShowHeldMesh(chunkPos);
            chunkManager.ReleaseRemesh(chunkPos);
        }
    }

    /// <summary>Whether <paramref name="tree"/> still waits for its swap, so its meshes must not be taken in yet.</summary>
    internal bool IsWaiting(TopplingTree tree) => _swaps.Exists(swap => swap.Fells.Exists(fell => fell.Tree == tree));

    private void MarkDirty(HashSet<Vector3> chunks)
    {
        foreach (var chunkPos in chunks)
        {
            if (chunkManager.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(chunkManager);
        }
    }

    // The cut cell is not among the felled blocks when it became a stump (the pivot is then on top of it) or burnt away
    private static Vector3[] CutCells(in TreeFell fell) => [fell.Pivot.Floor(), fell.Pivot.Floor() - Vector3.UnitY];
}
