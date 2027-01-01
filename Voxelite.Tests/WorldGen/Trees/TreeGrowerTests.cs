using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>Rules of <see cref="TreeGrower"/>.</summary>
public sealed class TreeGrowerTests
{
    private const int SeedA = 1234;

    private static readonly (int X, int Y, int Z)[] Positions =
        [(0, 1, 0), (37, 1, -12), (-200, 1, 91), (5, 1, 5)];

    public TreeGrowerTests() => TestContent.EnsureLoaded();

    /// <summary>A flat world whose ground top is y = 0, so a root stands at y = 1.</summary>
    private static VirtualTreeSpace Flat() => new((_, _) => 0);

    private static TreeGraph Grow(TreeSpecies species, (int X, int Y, int Z) pos, int seed, ITreeSpace? space = null) =>
        TreeGrower.GrowToMaturity(species, pos.X, pos.Y, pos.Z, space ?? Flat(), seed);

    [Fact]
    public void SameSeedAndPositionGrowTheSameTree()
    {
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
        {
            var first = Flat();
            var second = Flat();
            var a = TreeRasterizer.Rasterize(Grow(species, pos, SeedA, first), species, first);
            var b = TreeRasterizer.Rasterize(Grow(species, pos, SeedA, second), species, second);
            Assert.Equal(a, b);
        }
    }

    /// <summary>A chunk only looks for trees within a species' reach, so a cell past it would be cut off at a border.</summary>
    [Fact]
    public void GrowthStaysWithinTheSpeciesReach()
    {
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
        {
            var space = Flat();
            var reach = TreeRasterizer.ReachOf(species);
            foreach (var c in TreeRasterizer.Rasterize(Grow(species, pos, SeedA, space), species, space))
            {
                Assert.InRange(c.X - pos.X, -reach.Horizontal, reach.Horizontal);
                Assert.InRange(c.Z - pos.Z, -reach.Horizontal, reach.Horizontal);
                Assert.InRange(c.Y - pos.Y, -reach.Down, reach.Up);
            }
        }
    }

    [Fact]
    public void EveryWoodCellReachesTheRootThroughFaceAdjacentCells()
    {
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
        {
            var graph = Grow(species, pos, SeedA);
            var roots = 0;
            for (var i = 0; i < graph.Count; i++)
            {
                var n = graph[i];
                if (n.Parent < 0)
                {
                    roots++;
                    continue;
                }
                Assert.True(n.Parent < i);
                Assert.True(graph.IsFaceAdjacent(i, n.Parent));

                var at = i;
                var steps = 0;
                while (graph[at].Parent >= 0 && steps <= graph.Count)
                {
                    at = graph[at].Parent;
                    steps++;
                }
                Assert.Equal(TreeGraph.Root, at);
                Assert.True(steps <= graph.Count);
            }
            Assert.Equal(1, roots);
            Assert.True(graph[TreeGraph.Root].Parent < 0);
        }
    }

    [Fact]
    public void NoWoodInTerrainOrOccupiedCells()
    {
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
        {
            var rootX = pos.X;
            int Height(int x, int z) => x >= rootX + 2 ? 20 : 0;
            var space = new VirtualTreeSpace(Height);
            for (var y = 1; y <= 16; y++)
                space.Occupy(pos.X - 1, y, pos.Z);

            var cells = TreeRasterizer.Rasterize(Grow(species, pos, SeedA, space), species, space);
            foreach (var c in cells)
            {
                Assert.True(c.Y > Height(c.X, c.Z), $"{species.Name} wrote into terrain at {c}");
                Assert.False(space.IsOccupied(c.X, c.Y, c.Z), $"{species.Name} wrote into an occupied cell at {c}");
            }
        }
    }

    [Fact]
    public void EveryShippedSpeciesActuallyGrows()
    {
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
            Assert.True(Grow(species, pos, SeedA).Count > 1, $"{species.Name} did not grow at {pos}");
    }

    /// <summary>Every node of a graph as (cell, parent, pipe, thickness), in index order.</summary>
    private static List<(int X, int Y, int Z, int Parent, float Pipe, float Thick)> Nodes(TreeGraph graph)
    {
        var list = new List<(int, int, int, int, float, float)>(graph.Count);
        for (var i = 0; i < graph.Count; i++)
        {
            var n = graph[i];
            list.Add((n.X, n.Y, n.Z, n.Parent, n.PipePx, n.ThicknessPx));
        }
        return list;
    }

    /// <summary>A flat space with every wood cell of the graph occupied, like a stamped tree's.</summary>
    private static VirtualTreeSpace FlatAround(TreeGraph graph)
    {
        var space = Flat();
        for (var i = 0; i < graph.Count; i++)
        {
            var n = graph[i];
            space.Occupy(n.X, n.Y, n.Z);
        }
        return space;
    }

    [Fact]
    public void GrowFurtherOnlyAppends()
    {
        var anyGrew = false;
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
        {
            var graph = Grow(species, pos, SeedA);
            var space = FlatAround(graph);
            var before = Nodes(graph);
            var energy = TreeGrower.TreeEnergyAt(species, pos.X, pos.Y, pos.Z, SeedA);

            var added = TreeGrower.GrowFurther(graph, species, space, new SplitMix64(99), energy, 40, int.MaxValue);

            Assert.Equal(before.Count + added, graph.Count);
            for (var i = 0; i < before.Count; i++)
            {
                var n = graph[i];
                Assert.Equal((before[i].X, before[i].Y, before[i].Z, before[i].Parent), (n.X, n.Y, n.Z, n.Parent));
            }
            anyGrew |= added > 0;
        }
        Assert.True(anyGrew, "no species grew any further");
    }

    // --- GrowSteps: DevStudio's scrub path ---

    private static List<(int X, int Y, int Z)> NodeCells(TreeGraph graph)
    {
        var list = new List<(int, int, int)>(graph.Count);
        for (var i = 0; i < graph.Count; i++)
        {
            var n = graph[i];
            list.Add((n.X, n.Y, n.Z));
        }
        return list;
    }

    [Fact]
    public void AShorterGrowsNodesAreAPrefixOfALongerGrow()
    {
        foreach (var species in TreeSpeciesRegistry.All)
        foreach (var pos in Positions)
        {
            var max = species.MaturityStepsMax;
            var lengths = new[] { 0, 1, max / 3, max / 2, max }.Distinct().Order().ToArray();
            var grown = lengths
                .Select(n => NodeCells(TreeGrower.GrowSteps(species, pos.X, pos.Y, pos.Z, Flat(), SeedA, n, applyFeatures: false)))
                .ToArray();

            for (var a = 0; a < grown.Length; a++)
            for (var b = a + 1; b < grown.Length; b++)
            {
                Assert.True(grown[a].Count <= grown[b].Count, $"{species.Name}: {lengths[a]} pulses grew more than {lengths[b]}");
                Assert.Equal(grown[a], grown[b].Take(grown[a].Count));
            }
        }
    }
}
