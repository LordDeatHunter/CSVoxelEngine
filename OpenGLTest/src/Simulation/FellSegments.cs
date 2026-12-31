using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Simulation;

/// <summary>
/// GL-free breaking structure of a felled tree: the collected wood walked outward from the cut over its parent
/// edges and cut into short segments, along the stem and every branch alike, each joined to the one it grows from.
/// A struck segment comes loose from all its neighbors (<see cref="Split"/>), and a struck branch, the most fragile
/// part, shatters whole: every segment of the limb it is on, out from the stem, comes loose with it. A wide trunk's shells belong to the
/// segment of the core they ring, so it breaks into whole slices, and leaves go with the nearest wood. A pure
/// function of the blocks and the pivot, so a server and its clients break the same tree in the same places.
/// </summary>
internal sealed class FellSegments
{
    // The least wood that makes a segment of its own; a smaller twig stays on the wood it grows from
    private const int MinWood = 2;

    // Per block, its segment. Segments are numbered outward from the cut, so a segment's parent has a lower number
    private readonly int[] _segmentOf;
    private readonly List<int> _parentOf = [];
    // Per segment, the first segment of the limb it is on, or -1 for the stem
    private readonly List<int> _limbOf = [];

    /// <summary>How many segments the tree can break into.</summary>
    public int Count => _parentOf.Count;

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public FellSegments(IReadOnlyList<TopplingTree.FellBlock> blocks, Vector3 pivot)
    {
        _segmentOf = new int[blocks.Count];
        Array.Fill(_segmentOf, -1);

        var byCell = new Dictionary<long, int>();
        var root = -1;
        var best = float.MaxValue;
        for (var i = 0; i < blocks.Count; i++)
        {
            if (!BlockType.IsTreeWood(blocks[i].Id)) continue;
            byCell[Key(blocks[i].Cell)] = i;
            // The walk starts at the wood nearest the cut
            var d = Vector3.DistanceSquared(blocks[i].Cell + new Vector3(0.5f), pivot);
            if (d >= best) continue;
            best = d;
            root = i;
        }
        if (root < 0)
        {
            Array.Fill(_segmentOf, 0);
            _parentOf.Add(-1);
            _limbOf.Add(-1);
            return;
        }

        var parent = new int[blocks.Count];
        var order = Walk(blocks, byCell, root, parent);
        var (size, heavy) = Weigh(blocks, order, parent);
        // A giant breaks into longer segments instead of more of them: each piece is a body and a mesh
        var extra = 0;
        do Cut(blocks, order, parent, size, heavy, extra++);
        while (Count > SimulationConfig.TreeFellMaxSegments);
        AttachTheRest(blocks, order);
    }

    // The wood reached from the root over parent edges, nearest first, and the block each was reached from
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static List<int> Walk(IReadOnlyList<TopplingTree.FellBlock> blocks, Dictionary<long, int> byCell, int root, int[] parent)
    {
        Array.Fill(parent, -2);
        parent[root] = -1;
        var order = new List<int> { root };
        for (var head = 0; head < order.Count; head++)
        {
            var at = order[head];
            for (var dir = 0; dir < TreeDirections.Count; dir++)
            {
                var next = blocks[at].Cell + new Vector3(TreeDirections.Dx[dir], TreeDirections.Dy[dir], TreeDirections.Dz[dir]);
                if (!byCell.TryGetValue(Key(next), out var n) || parent[n] != -2) continue;
                if (!TreeWoodShape.Connects(blocks[at].Id, blocks[at].State, blocks[n].Id, blocks[n].State, dir)) continue;
                parent[n] = at;
                order.Add(n);
            }
        }
        return order;
    }

    // Per block, the wood (shells aside) growing from it, itself included, and the child that carries its limb on
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static (int[] Size, int[] Heavy) Weigh(IReadOnlyList<TopplingTree.FellBlock> blocks, List<int> order, int[] parent)
    {
        var size = new int[blocks.Count];
        var heavy = new int[blocks.Count];
        Array.Fill(heavy, -1);
        for (var k = order.Count - 1; k > 0; k--)
        {
            var at = order[k];
            var from = parent[at];
            if (!WoodState.IsShell(blocks[at].State)) size[at]++;
            size[from] += size[at];
            if (heavy[from] < 0 || Rank(at).CompareTo(Rank(heavy[from])) > 0) heavy[from] = at;
        }
        return (size, heavy);

        // The thickest child carries the limb on, the one with the most wood on it among equals, a shell never
        (int, int) Rank(int i) => (WoodState.IsShell(blocks[i].State) ? 0 : WoodState.DiameterPx(blocks[i].State), size[i]);
    }

    // The wood is cut every few blocks (`extra` more than the least) along the stem and each branch, and every fork
    // off either is a joint too. The stem ends where its wood is thinner than half the trunk's at the cut
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Cut(IReadOnlyList<TopplingTree.FellBlock> blocks, List<int> order, int[] parent, int[] size, int[] heavy, int extra)
    {
        _parentOf.Clear();
        _limbOf.Clear();
        _parentOf.Add(-1);
        _limbOf.Add(-1);
        var stemPx = WoodState.DiameterPx(blocks[order[0]].State) / 2;
        var run = new int[blocks.Count];
        run[order[0]] = 1;
        _segmentOf[order[0]] = 0;
        var least = MinWood + extra / 2;
        for (var k = 1; k < order.Count; k++)
        {
            var at = order[k];
            var from = parent[at];
            var limb = _limbOf[_segmentOf[from]];
            var leavesStem = limb < 0 && (heavy[from] != at || WoodState.DiameterPx(blocks[at].State) < stemPx);
            var length = extra + (limb < 0 ? SimulationConfig.TreeFellSegmentLength : SimulationConfig.TreeFellBranchSegmentLength);
            if (!WoodState.IsShell(blocks[at].State) && size[at] >= (leavesStem ? least - 1 : least)
                && (leavesStem || heavy[from] != at || run[from] >= length))
            {
                _segmentOf[at] = _parentOf.Count;
                _parentOf.Add(_segmentOf[from]);
                _limbOf.Add(leavesStem ? _segmentOf[at] : limb);
                run[at] = 1;
                continue;
            }
            _segmentOf[at] = _segmentOf[from];
            run[at] = run[from] + 1;
        }
    }

    // Leaves, and wood the walk never reached (shells whose way to the core was cut), go with the nearest walked wood
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void AttachTheRest(IReadOnlyList<TopplingTree.FellBlock> blocks, List<int> order)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            if (_segmentOf[i] >= 0) continue;
            var nearest = order[0];
            var nearestDistance = float.MaxValue;
            foreach (var w in order)
            {
                var d = Vector3.DistanceSquared(blocks[i].Cell, blocks[w].Cell);
                if (d >= nearestDistance) continue;
                nearestDistance = d;
                nearest = w;
            }
            _segmentOf[i] = _segmentOf[nearest];
        }
    }

    /// <summary>The segment block <paramref name="index"/> belongs to.</summary>
    public int SegmentOf(int index) => _segmentOf[index];

    /// <summary>Whether block <paramref name="index"/> is on a branch (its wood or a leaf on it), not on the stem.</summary>
    public bool IsBranch(int index) => _limbOf[_segmentOf[index]] >= 0;

    /// <summary>
    /// Splits a piece made of <paramref name="blocks"/> at every joint of its <paramref name="struck"/> segments: each
    /// of those comes loose alone, a struck branch with every segment of its limb, and what is left between them stays
    /// whole. The piece nearest the cut is first; a
    /// single one means nothing broke.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public List<List<int>> Split(IReadOnlyList<int> blocks, IReadOnlySet<int> struck)
    {
        var present = new SortedSet<int>();
        foreach (var i in blocks)
            present.Add(_segmentOf[i]);

        var limbs = new HashSet<int>();
        foreach (var segment in struck)
            if (_limbOf[segment] >= 0) limbs.Add(_limbOf[segment]);
        bool Loose(int segment) => struck.Contains(segment) || limbs.Contains(_limbOf[segment]);

        var pieces = new List<List<int>>();
        var pieceOf = new Dictionary<int, List<int>>();
        // Ascending, so a segment's parent already has its piece
        foreach (var segment in present)
        {
            var from = _parentOf[segment];
            if (from >= 0 && !Loose(segment) && !Loose(from) && pieceOf.TryGetValue(from, out var piece))
            {
                pieceOf[segment] = piece;
                continue;
            }
            pieces.Add(pieceOf[segment] = []);
        }

        foreach (var i in blocks)
            pieceOf[_segmentOf[i]].Add(i);
        return pieces;
    }

    private static long Key(Vector3 cell) => CellKey.Pack((int)cell.X, (int)cell.Y, (int)cell.Z);
}
