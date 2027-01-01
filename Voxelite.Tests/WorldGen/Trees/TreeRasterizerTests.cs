using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>Rules of <see cref="TreeRasterizer"/> and <see cref="LeafCluster"/>.</summary>
public sealed class TreeRasterizerTests
{
    private const int Seed = 1234;

    private static readonly (int X, int Y, int Z)[] Positions =
        [(0, 1, 0), (37, 1, -12), (-200, 1, 91), (5, 1, 5)];

    public TreeRasterizerTests() => TestContent.EnsureLoaded();

    /// <summary>A flat world whose ground top is y = 0, so a root stands at y = 1.</summary>
    private static VirtualTreeSpace Flat() => new((_, _) => 0);

    private static TreeGraph Grow(TreeSpecies species, (int X, int Y, int Z) pos, ITreeSpace space) =>
        TreeGrower.GrowToMaturity(species, pos.X, pos.Y, pos.Z, space, Seed);

    private static long Key(int x, int y, int z) => CellKey.Pack(x, y, z);

    /// <summary>Every shipped species plus the synthetic wide ones, so the shell rules are exercised.</summary>
    private static IEnumerable<TreeSpecies> SpeciesWithWide => TreeSpeciesRegistry.All.Concat(WideTreeSpecies.AllShapes);

    [Fact]
    public void EveryLeafIsWithinHydrationOfALiveTip()
    {
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
        {
            var space = Flat();
            var graph = Grow(species, pos, space);
            var cells = TreeRasterizer.Rasterize(graph, species, space);

            foreach (var c in cells)
            {
                if (c.Block == species.WoodId || c.Block == species.VineId)
                    continue;
                Assert.True(species.HasLeaves, $"{species.Name} is leafless but emitted {c}");

                var h = LeafState.Hydration(c.State);
                Assert.InRange(h, 1, LeafState.MaxHydration);

                var radius = LeafCluster.ClusterRadius(species, graph);
                var expected = int.MinValue;
                var nearest = int.MaxValue;
                for (var t = 0; t < graph.Count; t++)
                {
                    if (!LeafCluster.IsLiveTip(graph, species, t))
                        continue;
                    var tip = graph[t];
                    int dx = c.X - tip.X, dy = c.Y - tip.Y, dz = c.Z - tip.Z;
                    nearest = Math.Min(nearest, LeafCluster.Distance(species.LeafShape, dx, dy, dz));
                    expected = Math.Max(expected, LeafCluster.HydrationFromTip(species, radius, LeafCluster.IsLeader(graph, t), dx, dy, dz));
                }

                Assert.Equal(expected, h);
                Assert.True(expected >= 1);
                Assert.Equal(h, LeafCluster.HydrationAt(graph, species, c.X, c.Y, c.Z));
                Assert.True(nearest <= species.LeafHydration - h);
            }
        }
    }

    [Fact]
    public void LeavesNeverOverwriteWoodTerrainOrOccupiedCells()
    {
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
        {
            var rootX = pos.X;
            int Height(int x, int z) => x >= rootX + 2 ? 20 : 0;
            var space = new VirtualTreeSpace(Height);
            for (var y = 1; y <= 16; y++)
            {
                space.Occupy(pos.X - 1, y, pos.Z);
                space.Occupy(pos.X, y, pos.Z - 2);
            }

            var cells = TreeRasterizer.Rasterize(Grow(species, pos, space), species, space);
            var wood = new HashSet<long>();
            foreach (var c in cells)
            {
                if (c.Block == species.WoodId)
                    wood.Add(Key(c.X, c.Y, c.Z));
            }

            var leaves = new HashSet<long>();
            foreach (var c in cells)
            {
                if (c.Block == species.WoodId)
                    continue;
                var key = Key(c.X, c.Y, c.Z);
                Assert.True(leaves.Add(key), $"{species.Name} emitted the leaf {c} twice");
                Assert.DoesNotContain(key, wood);
                Assert.False(space.IsOccupied(c.X, c.Y, c.Z), $"{species.Name} put a leaf in an occupied cell at {c}");
                Assert.True(c.Y > Height(c.X, c.Z), $"{species.Name} put a leaf in terrain at {c}");
            }
        }
    }

    [Fact]
    public void EveryParentCodeDecodesOntoAWoodCell()
    {
        foreach (var species in SpeciesWithWide)
        foreach (var pos in Positions)
        {
            var space = new VirtualTreeSpace((_, _) => 0, (x, y, z) => x == pos.X && z == pos.Z && y < pos.Y);
            var cells = TreeRasterizer.Rasterize(Grow(species, pos, space), species, space);

            var wood = new HashSet<long>();
            foreach (var c in cells)
            {
                if (c.Block == species.WoodId)
                    wood.Add(Key(c.X, c.Y, c.Z));
            }

            var roots = 0;
            foreach (var c in cells)
            {
                if (c.Block != species.WoodId)
                    continue;
                Assert.False(WoodState.IsDetached(c.State));
                if (WoodState.IsRoot(c.State))
                    roots++;
                if (WoodState.TryParentOffset(c.State, out var dx, out var dy, out var dz))
                    Assert.Contains(Key(c.X + dx, c.Y + dy, c.Z + dz), wood);
            }
            Assert.Equal(1, roots);
        }
    }

    /// <summary>The wood cells of a rasterization by cell key.</summary>
    private static Dictionary<long, TreeCell> WoodByKey(List<TreeCell> cells, int woodCount)
    {
        var wood = new Dictionary<long, TreeCell>();
        for (var i = 0; i < woodCount; i++)
            wood[Key(cells[i].X, cells[i].Y, cells[i].Z)] = cells[i];
        return wood;
    }

    /// <summary>
    /// Follows a shell's parent codes through the output wood until a trunk-chain node: returns
    /// that node and fills <paramref name="visited"/> with every cell on the way (the shell first,
    /// the core excluded), or -1 when the chain leaves the wood or never reaches the trunk.
    /// </summary>
    private static int CoreOf(TreeGraph graph, HashSet<int> trunk, Dictionary<long, TreeCell> wood, TreeCell shell,
        List<TreeCell> visited)
    {
        visited.Clear();
        var cur = shell;
        for (var guard = 0; guard <= wood.Count; guard++)
        {
            var node = graph.NodeAt(cur.X, cur.Y, cur.Z);
            if (node >= 0 && trunk.Contains(node))
                return node;
            visited.Add(cur);
            if (!WoodState.TryParentOffset(cur.State, out var dx, out var dy, out var dz)
                || !wood.TryGetValue(Key(cur.X + dx, cur.Y + dy, cur.Z + dz), out var next))
                return -1;
            cur = next;
        }
        return -1;
    }

    private static HashSet<int> TrunkSet(TreeGraph graph, TreeSpecies species)
    {
        var chain = new List<int>();
        TreeRasterizer.TrunkChain(graph, species, chain);
        return chain.ToHashSet();
    }

    [Fact]
    public void EveryShellChainsToItsCoreInsideTheFootprint()
    {
        var shells = 0;
        var visited = new List<TreeCell>();
        foreach (var species in WideTreeSpecies.AllShapes)
        foreach (var pos in Positions)
        {
            var space = Flat();
            var graph = Grow(species, pos, space);
            var cells = TreeRasterizer.Rasterize(graph, species, space, out var woodCount);
            var wood = WoodByKey(cells, woodCount);
            var trunk = TrunkSet(graph, species);

            for (var i = graph.Count; i < woodCount; i++)
            {
                var c = cells[i];
                shells++;
                var core = CoreOf(graph, trunk, wood, c, visited);
                Assert.True(core >= 0, $"{species.Name}: shell {c} chains to no core");
                var n = graph[core];
                Assert.Equal(n.Y, c.Y);
                Assert.Equal(Math.Abs(c.X - n.X) + Math.Abs(c.Z - n.Z), visited.Count);

                var r = TreeRasterizer.BlockRadius(n.ThicknessPx);
                foreach (var v in visited)
                    Assert.True(TreeRasterizer.InFootprint(species.TrunkShape, r, v.X - n.X, v.Z - n.Z),
                        $"{species.Name}: {v} lies outside the radius-{r} footprint of core {core}");
            }
        }
        Assert.True(shells > 0, "no wide species emitted a shell");
    }
}
