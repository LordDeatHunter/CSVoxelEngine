using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Trees.Features;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// The virtual node graph one tree grows in before it is rasterized: one node per wood cell,
/// int-indexed, with the root (the base cell) at index <see cref="Root"/>. Every node but the
/// root has a parent one face step away, and children always index above their parents, so a
/// reverse index sweep is a valid post-order. Per-tree mutable state with a single owner; not
/// thread-safe.
/// </summary>
public sealed class TreeGraph
{
    /// <summary>One wood cell of the tree.</summary>
    public struct Node
    {
        /// <summary>World cell of the node.</summary>
        public int X, Y, Z;

        /// <summary>Index of the parent node, -1 on the root.</summary>
        public int Parent;

        /// <summary>Direction 0..5 toward the parent, <see cref="WoodState.ParentRoot"/> on the root.</summary>
        public int ParentDir;

        /// <summary>First child and next sibling indices, -1 for none.</summary>
        public int FirstChild, NextSibling;

        /// <summary>Number of children.</summary>
        public int ChildCount;

        /// <summary>Raw pipe-model diameter in pixels, girth-free.</summary>
        public float PipePx;

        /// <summary>Displayed diameter in pixels, what the rasterizer encodes.</summary>
        public float ThicknessPx;

        /// <summary>Whether the node was appended by a post-growth feature (roots).</summary>
        public bool IsFeature;

        /// <summary>
        /// Lower bound on the displayed thickness. A node rebuilt from the world gets its stored
        /// diameter, so a rebuilt tree never thins (a cut limb does not shrink the trunk); 0 for
        /// grown nodes.
        /// </summary>
        public float FloorPx;
    }

    /// <summary>Index of the root node.</summary>
    public const int Root = 0;

    private Node[] _nodes = new Node[32];
    private int _count;
    // Open-addressed table of node index + 1 by cell (0: empty), twice as long as the node array. Membership only,
    // never iterated, so its order never leaks into output. Growth asks it of every face it could take.
    private int[] _slots = new int[64];
    private int _maxY;

    /// <summary>Creates a graph holding only the root at the given cell.</summary>
    public TreeGraph(int x, int y, int z, float thicknessPx)
    {
        _nodes[Root] = new Node
        {
            X = x, Y = y, Z = z,
            Parent = -1,
            ParentDir = WoodState.ParentRoot,
            FirstChild = -1,
            NextSibling = -1,
            PipePx = thicknessPx,
            ThicknessPx = thicknessPx,
        };
        _count = 1;
        _slots[SlotOf(x, y, z)] = Root + 1;
        _maxY = y;
    }

    /// <summary>
    /// How many levels from the root's up hold feature nodes off the root column: 0, 1 with sprawling roots, or with a buttress 1 (its
    /// fins) or its depth, the feature's depth with root flares (their tallest), or <see cref="WorldGenerationConfig.TreePropRootMaxStart"/> + 1 with prop roots (their arches). The
    /// compiler keeps <c>growth.lowestBranchHeight</c> at or above it.
    /// </summary>
    public static int FeatureLevels(TreeSpecies species)
    {
        var levels = 0;
        for (var f = 0; f < species.Features.Count; f++)
        {
            var name = species.Features[f].Feature.Name;
            if (name == "buttress") levels = Math.Max(levels, Math.Max(1, species.Features[f].Depth));
            else if (name == SprawlingRootsFeature.FeatureName) levels = Math.Max(levels, 1);
            else if (name == RootFlaresFeature.FeatureName) levels = Math.Max(levels, species.Features[f].Depth);
            else if (name == "prop_roots") levels = Math.Max(levels, WorldGenerationConfig.TreePropRootMaxStart + 1);
        }
        return levels;
    }

    /// <summary>
    /// Rebuilds a tree's graph from the world's wood state bytes, starting at the root cell
    /// (x, y, z), which must hold <see cref="TreeSpecies.WoodId"/> with the
    /// <see cref="WoodState.ParentRoot"/> parent code; null otherwise. The walk is breadth-first
    /// over child edges only: a face neighbor is a child when it holds the species' wood, is
    /// not detached, is not a wide trunk's shell (<see cref="WoodState.IsShell"/>: shells are
    /// rasterized around the trunk chain, never graph nodes) and its stored parent offset lands
    /// exactly on the current cell. Detached cells and cells whose parent no longer exists are
    /// therefore never reached, so a cut branch stays cut. A node below the root's level loads as
    /// a feature node (roots), which is exact because <see cref="TreeGrower.Pulse(TreeGraph, TreeSpecies, ITreeSpace, SplitMix64)"/> never
    /// descends below the root's feature levels (<see cref="Logics.IGrowthLogic.MayDescend"/>); for a species with a <c>buttress</c> feature a node off the root column at the root's own
    /// level loads as a feature node too (a fin), and for one with <c>prop_roots</c> a node off the root column up
    /// to <see cref="WorldGenerationConfig.TreePropRootMaxStart"/> over it (a prop root's arch), which is exact
    /// because the compiler requires such a species' <c>growth.lowestBranchHeight</c> to sit above those levels,
    /// so growth never leaves the root column there. Every node's thickness floor
    /// (<see cref="Node.FloorPx"/>) is its stored diameter, so a later
    /// <see cref="TreeGrower.Thicken"/> never thins the tree; until the caller runs it, the
    /// thickness floats are just those integer diameters. A wide trunk's core only stores the
    /// full-cube code, so for a species that can grow shells each trunk-chain node (the root and
    /// every node reached from it straight up) also measures its shell radius R from the shells
    /// around it, and its floor becomes at least <see cref="TreeRasterizer.MinDiameterPx"/>(R);
    /// species that never grow shells skip those reads. Returns null when a read hits an
    /// unloaded chunk (the tree may continue there, and a partial graph must never grow) or the
    /// walk passes <see cref="SimulationConfig.TreeGrowNodeCap"/> nodes.
    /// </summary>
    public static TreeGraph? FromWorld(TreeCellReader read, TreeSpecies species, int x, int y, int z)
    {
        if (!read(x, y, z, out var rootId, out var rootState)
            || rootId != species.WoodId
            || !WoodState.IsRoot(rootState))
            return null;

        // Two species may share a wood (the river country's trees): the tallest features of either are read as features
        var featureLevels = 0;
        foreach (var sharing in TreeSpeciesRegistry.All)
            if (sharing.WoodId == species.WoodId)
                featureLevels = Math.Max(featureLevels, FeatureLevels(sharing));
        featureLevels = Math.Min(featureLevels, Math.Max(species.LowestBranchHeight, FeatureLevels(species)));
        // 0 for every species that never grows shells, which then skips the girth reads
        var maxShellR = TreeRasterizer.BlockRadius(species.MaxPx);

        float rootPx = WoodState.DiameterPx(rootState);
        var graph = new TreeGraph(x, y, z, rootPx);
        graph.SetFloor(Root, rootPx);
        if (maxShellR > 0 && !TryFloorWideCore(graph, read, species, Root, rootState, maxShellR))
            return null;

        // The trunk chain's top so far: the root, then each child loaded straight up from it.
        var trunkTip = Root;

        // The node index is the queue, so children always index above their parents.
        for (var head = 0; head < graph.Count; head++)
        {
            // Copy before any AddChild: the node reference is invalidated by a reallocation.
            int cx = graph._nodes[head].X, cy = graph._nodes[head].Y, cz = graph._nodes[head].Z;
            for (var dir = 0; dir < TreeDirections.Count; dir++)
            {
                int nx = cx + TreeDirections.Dx[dir];
                int ny = cy + TreeDirections.Dy[dir];
                int nz = cz + TreeDirections.Dz[dir];
                if (!read(nx, ny, nz, out var id, out var state))
                    return null;
                if (id != species.WoodId || WoodState.IsDetached(state) || WoodState.IsShell(state))
                    continue;
                if (!WoodState.TryParentOffset(state, out var pdx, out var pdy, out var pdz)
                    || nx + pdx != cx || ny + pdy != cy || nz + pdz != cz)
                    continue;
                if (graph.Occupies(nx, ny, nz))
                    continue;
                if (graph.Count >= SimulationConfig.TreeGrowNodeCap)
                    return null;

                float d = WoodState.DiameterPx(state);
                var feature = ny < y || (ny < y + featureLevels && (nx != x || nz != z));
                var child = graph.AddChild(head, dir, d, feature);
                graph.SetFloor(child, d);

                if (head == trunkTip && dir == TreeDirections.Up)
                {
                    trunkTip = child;
                    if (maxShellR > 0 && !TryFloorWideCore(graph, read, species, child, state, maxShellR))
                        return null;
                }
                else if (maxShellR > 0 && !feature && species.Logic.LeansTrunk
                         && !TryFloorWideCore(graph, read, species, child, state, maxShellR))
                    return null;
            }
        }

        return graph;
    }

    // The eight lines a core's shell radius is measured along, as a step plus a fixed Z offset:
    // (±k, 0) and (0, ±k) on the axes, and (±k, ±1) beside the X axis, whose shells point their
    // parent along X too. The (±k, ±1) lines still measure R at the root's level when buttress
    // fins stand on the axes in place of the on-axis shells.
    private static readonly int[] LineStepX = [1, -1, 0, 0, 1, 1, -1, -1];
    private static readonly int[] LineStepZ = [0, 0, 1, -1, 0, 0, 0, 0];
    private static readonly int[] LineOffZ = [0, 0, 0, 0, 1, -1, 1, -1];

    /// <summary>
    /// Raises a trunk-chain node's floor to the diameter its shells imply. A core stored as a full
    /// cube measures R, the longest run k (up to <paramref name="maxR"/>) of cells 1..k along one
    /// of the measuring lines that all hold the species' wood, attached, as shells whose parent
    /// offset points one step back along the line; R of at least 1 floors the node at
    /// <see cref="TreeRasterizer.MinDiameterPx"/>(R). A mismeasured R only ever weakens the floor,
    /// since <see cref="TreeGrower.Thicken"/> rebuilds the pipe from the topology. False when a
    /// read hits an unloaded chunk.
    /// </summary>
    private static bool TryFloorWideCore(TreeGraph graph, TreeCellReader read, TreeSpecies species,
        int node, byte coreState, int maxR)
    {
        if (!WoodState.IsFullCube(coreState))
            return true;

        int cx = graph._nodes[node].X, cy = graph._nodes[node].Y, cz = graph._nodes[node].Z;
        var radius = 0;
        for (var line = 0; line < LineStepX.Length && radius < maxR; line++)
        {
            int sx = LineStepX[line], sz = LineStepZ[line], oz = LineOffZ[line];
            var run = 0;
            for (var k = 1; k <= maxR; k++)
            {
                if (!read(cx + sx * k, cy, cz + sz * k + oz, out var id, out var state))
                    return false;
                if (id != species.WoodId || WoodState.IsDetached(state) || !WoodState.IsShell(state)
                    || !WoodState.TryParentOffset(state, out var pdx, out var pdy, out var pdz)
                    || pdx != -sx || pdy != 0 || pdz != -sz)
                    break;
                run = k;
            }
            radius = Math.Max(radius, run);
        }

        if (radius >= 1)
            graph.SetFloor(node, MathF.Max(graph._nodes[node].FloorPx, TreeRasterizer.MinDiameterPx(radius)));
        return true;
    }

    /// <summary>Number of nodes, root included.</summary>
    public int Count => _count;

    /// <summary>Root cell X.</summary>
    public int RootX => _nodes[Root].X;

    /// <summary>Root cell Y.</summary>
    public int RootY => _nodes[Root].Y;

    /// <summary>Root cell Z.</summary>
    public int RootZ => _nodes[Root].Z;

    /// <summary>Highest node Y in the graph.</summary>
    public int MaxY => _maxY;

    /// <summary>
    /// The node at index <paramref name="i"/>. The reference points into the node array, which
    /// <see cref="AddChild"/> may reallocate: copy the fields you need before adding a node and
    /// never hold the reference across an add.
    /// </summary>
    public ref readonly Node this[int i]
    {
        get
        {
            CheckIndex(i);
            return ref _nodes[i];
        }
    }

    /// <summary>Number of children of node <paramref name="i"/>.</summary>
    public int ChildCount(int i)
    {
        CheckIndex(i);
        return _nodes[i].ChildCount;
    }

    /// <summary>
    /// Appends a child one face step from <paramref name="parent"/> in direction
    /// <paramref name="dir"/> and returns its index, which is always above the parent's.
    /// Throws when the cell is already held by the graph.
    /// </summary>
    public int AddChild(int parent, int dir, float thicknessPx, bool feature = false)
    {
        CheckIndex(parent);
        CheckDir(dir);

        var x = _nodes[parent].X + TreeDirections.Dx[dir];
        var y = _nodes[parent].Y + TreeDirections.Dy[dir];
        var z = _nodes[parent].Z + TreeDirections.Dz[dir];
        if (Occupies(x, y, z))
            throw new InvalidOperationException($"The tree already holds the cell ({x}, {y}, {z}).");

        if (_count == _nodes.Length)
            Grow();

        var index = _count++;
        _nodes[index] = new Node
        {
            X = x, Y = y, Z = z,
            Parent = parent,
            ParentDir = TreeDirections.Opposite(dir),
            FirstChild = -1,
            NextSibling = -1,
            PipePx = thicknessPx,
            ThicknessPx = thicknessPx,
            IsFeature = feature,
        };
        _slots[SlotOf(x, y, z)] = index + 1;

        // Append at the tail so the child list keeps insertion order.
        if (_nodes[parent].FirstChild < 0)
        {
            _nodes[parent].FirstChild = index;
        }
        else
        {
            var c = _nodes[parent].FirstChild;
            while (_nodes[c].NextSibling >= 0)
                c = _nodes[c].NextSibling;
            _nodes[c].NextSibling = index;
        }
        _nodes[parent].ChildCount++;

        if (y > _maxY)
            _maxY = y;
        return index;
    }

    /// <summary>The child of <paramref name="node"/> one step in <paramref name="dir"/>, or -1.</summary>
    public int ChildIn(int node, int dir)
    {
        CheckIndex(node);
        CheckDir(dir);
        var parentDir = TreeDirections.Opposite(dir);
        for (var c = _nodes[node].FirstChild; c >= 0; c = _nodes[c].NextSibling)
        {
            if (_nodes[c].ParentDir == parentDir)
                return c;
        }
        return -1;
    }

    /// <summary>What <see cref="ChildIn"/> answers for every direction, into <paramref name="into"/>
    /// (<see cref="TreeDirections.Count"/> long).</summary>
    internal void ChildrenOf(int node, Span<int> into)
    {
        CheckIndex(node);
        into.Fill(-1);
        for (var c = _nodes[node].FirstChild; c >= 0; c = _nodes[c].NextSibling)
            into[TreeDirections.Opposite(_nodes[c].ParentDir)] = c;
    }

    /// <summary>Whether the graph holds a node at the cell.</summary>
    public bool Occupies(int x, int y, int z) => _slots[SlotOf(x, y, z)] != 0;

    /// <summary>Index of the node at the cell, or -1 when the graph holds none there.</summary>
    public int NodeAt(int x, int y, int z) => _slots[SlotOf(x, y, z)] - 1;

    // The slot holding the cell's node, or the empty one it would take
    private int SlotOf(int x, int y, int z)
    {
        var mask = _slots.Length - 1;
        var slot = (int)((uint)((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) * 2654435769u >> 12) & mask;
        while (_slots[slot] is var held && held != 0)
        {
            ref readonly var n = ref _nodes[held - 1];
            if (n.X == x && n.Y == y && n.Z == z) return slot;
            slot = (slot + 1) & mask;
        }
        return slot;
    }

    private void Grow()
    {
        Array.Resize(ref _nodes, _nodes.Length * 2);
        _slots = new int[_nodes.Length * 2];
        for (var i = 0; i < _count; i++)
            _slots[SlotOf(_nodes[i].X, _nodes[i].Y, _nodes[i].Z)] = i + 1;
    }

    /// <summary>Sets a node's raw pipe and displayed diameters.</summary>
    public void SetThickness(int i, float pipePx, float thicknessPx)
    {
        CheckIndex(i);
        _nodes[i].PipePx = pipePx;
        _nodes[i].ThicknessPx = thicknessPx;
    }

    /// <summary>Sets a node's thickness floor (<see cref="Node.FloorPx"/>).</summary>
    public void SetFloor(int i, float floorPx)
    {
        CheckIndex(i);
        _nodes[i].FloorPx = floorPx;
    }

    /// <summary>Whether two nodes sit exactly one face step apart.</summary>
    public bool IsFaceAdjacent(int a, int b)
    {
        CheckIndex(a);
        CheckIndex(b);
        return Math.Abs(_nodes[a].X - _nodes[b].X)
             + Math.Abs(_nodes[a].Y - _nodes[b].Y)
             + Math.Abs(_nodes[a].Z - _nodes[b].Z) == 1;
    }

    private void CheckIndex(int i)
    {
        if ((uint)i >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(i), i, $"Node index must be 0..{_count - 1}.");
    }

    private static void CheckDir(int dir)
    {
        if ((uint)dir >= TreeDirections.Count)
            throw new ArgumentOutOfRangeException(nameof(dir), dir, $"Direction must be 0..{TreeDirections.Count - 1}.");
    }
}
