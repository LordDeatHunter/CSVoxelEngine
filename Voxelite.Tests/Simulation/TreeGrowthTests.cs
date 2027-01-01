using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>Rules of <see cref="TreeGrowthWriter"/> on stamped trees.</summary>
public sealed class TreeGrowthTests
{
    private const int Seed = 4242;
    private const int BaseX = 500_008, RootY = 1, RootZ = -400_008;
    private const int TestSpacing = 64;

    public TreeGrowthTests() => TestContent.EnsureLoaded();

    private static IEnumerable<TreeSpecies> LeafySpecies => StampedTree.WorldgenSpecies.Where(s => s.HasLeaves);

    private static int RootXOf(int test) => BaseX + test * TestSpacing;

    private static StampedTree StampLoaded(TreeSpecies species, int rootX, int margin = 0)
    {
        var tree = StampedTree.Stamp(species, Seed, rootX, RootY, RootZ);
        var reach = TreeRasterizer.ReachOf(species);
        tree.LoadAround(margin > 0 ? margin : 2 * reach.Horizontal);
        return tree;
    }

    /// <summary>The window a grow can read or write around a root.</summary>
    private static ((int X, int Y, int Z) Min, (int X, int Y, int Z) Max) ReachBox(TreeSpecies species, int rootX)
    {
        var reach = TreeRasterizer.ReachOf(species);
        return ((rootX - reach.Horizontal, RootY - reach.Down - 1, RootZ - reach.Horizontal),
            (rootX + reach.Horizontal, RootY + reach.Up, RootZ + reach.Horizontal));
    }

    private static Dictionary<(int X, int Y, int Z), (ushort Id, byte State)> SnapshotReach(
        StampedTree tree, int rootX)
    {
        var (min, max) = ReachBox(tree.Species, rootX);
        return StampedTree.Snapshot(tree.Chunks, min, max);
    }

    private static TreeGrowthResult Grow(TreeGrowthWriter writer, StampedTree tree, int rootX, int steps,
        FluidManager? fluids = null, LeafDecayManager? decay = null) =>
        writer.Grow(tree.Chunks, tree.Species, rootX, RootY, RootZ, steps, Seed, fluids, decay);

    private static TreeGraph Rebuild(StampedTree tree, int rootX)
    {
        var graph = TreeGraph.FromWorld(tree.Chunks.TryGetCell, tree.Species, rootX, RootY, RootZ);
        Assert.NotNull(graph);
        return graph;
    }

    private static List<(int X, int Y, int Z)> Diff(
        Dictionary<(int X, int Y, int Z), (ushort Id, byte State)> before,
        Dictionary<(int X, int Y, int Z), (ushort Id, byte State)> after) =>
        after.Where(kv => !before.TryGetValue(kv.Key, out var b) || b != kv.Value).Select(kv => kv.Key).ToList();

    /// <summary>Clears a stamped tree's limb cell, leaving its subtree's wood standing orphaned.</summary>
    private static (int X, int Y, int Z) CutLimb(StampedTree tree, out HashSet<(int X, int Y, int Z)> orphans)
    {
        var limb = StampedTree.PickLimb(tree.Graph);
        Assert.True(limb > 0, $"{tree.Species.Name} has no limb to cut");
        var cell = ((int)tree.CellOf(limb).X, (int)tree.CellOf(limb).Y, (int)tree.CellOf(limb).Z);
        orphans = StampedTree.SubtreeOf(tree.Graph, limb)
            .Where(i => i != limb)
            .Select(i => ((int)tree.CellOf(i).X, (int)tree.CellOf(i).Y, (int)tree.CellOf(i).Z))
            .ToHashSet();
        tree.Write(cell, 0, 0);
        return cell;
    }

    [Fact]
    public void RebuildingAnIntactTreeRewritesNothing()
    {
        var test = 0;
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var rootX = RootXOf(test++);
            var tree = StampLoaded(species, rootX);
            var before = SnapshotReach(tree, rootX);

            var result = Grow(new TreeGrowthWriter(), tree, rootX, 0);

            Assert.Equal(TreeGrowthStatus.Grew, result.Status);
            Assert.Equal(0, result.CellsWritten);
            Assert.Empty(Diff(before, SnapshotReach(tree, rootX)));
        }
    }

    [Fact]
    public void GrowthNeverThinsTheTree()
    {
        var test = 30;
        foreach (var species in LeafySpecies)
        {
            var rootX = RootXOf(test++);
            var tree = StampLoaded(species, rootX);
            CutLimb(tree, out _);
            var before = Rebuild(tree, rootX);
            var codes = Enumerable.Range(0, before.Count).ToDictionary(
                i => (before[i].X, before[i].Y, before[i].Z), i => tree.Read((before[i].X, before[i].Y, before[i].Z)).State);

            Grow(new TreeGrowthWriter(), tree, rootX, 40);

            foreach (var (cell, state) in codes)
            {
                var (id, now) = tree.Read(cell);
                Assert.Equal(species.WoodId, id);
                Assert.True(WoodState.Thickness(now) >= WoodState.Thickness(state),
                    $"{species.Name}: {cell} thinned from {WoodState.Thickness(state)} to {WoodState.Thickness(now)}");
            }
        }
    }

    [Fact]
    public void GrowthNeverOverwritesForeignBlocks()
    {
        var test = 40;
        foreach (var species in LeafySpecies)
        {
            var rootX = RootXOf(test++);
            var tree = StampLoaded(species, rootX);
            var other = LeafySpecies.FirstOrDefault(s => s.LeavesId != species.LeavesId);
            var kinds = new List<(ushort Id, byte State)>
            {
                (TerrainGenerator.RockBlock, 0),
                (species.LeavesId, LeafState.Encode(1, true)),
            };
            if (other != null)
                kinds.Add((other.LeavesId, LeafState.Encode(1, false)));

            var (min, max) = ReachBox(species, rootX);
            var sprinkle = new Dictionary<(int X, int Y, int Z), (ushort Id, byte State)>();
            foreach (var (cell, value) in StampedTree.Snapshot(tree.Chunks, min, max))
            {
                if (value.Id != 0 || Math.Abs(cell.X + cell.Y + cell.Z) % 5 != 0)
                    continue;
                var kind = kinds[sprinkle.Count % kinds.Count];
                sprinkle[cell] = kind;
                tree.Write(cell, kind.Id, kind.State);
            }

            var writer = new TreeGrowthWriter();
            for (var call = 0; call < 3; call++)
                Grow(writer, tree, rootX, 30);

            foreach (var (cell, value) in sprinkle)
                Assert.Equal(value, tree.Read(cell));
        }
    }

    [Fact]
    public void GrowthIsDeterministic()
    {
        var test = 70;
        foreach (var species in LeafySpecies)
        {
            var rootX = RootXOf(test++);
            var a = StampLoaded(species, rootX);
            var b = StampLoaded(species, rootX);
            var writerA = new TreeGrowthWriter();
            var writerB = new TreeGrowthWriter();

            for (var call = 0; call < 2; call++)
                Assert.Equal(Grow(writerA, a, rootX, 25), Grow(writerB, b, rootX, 25));

            var snapA = SnapshotReach(a, rootX);
            var snapB = SnapshotReach(b, rootX);
            Assert.Equal(snapA.Count, snapB.Count);
            foreach (var (cell, value) in snapA)
                Assert.Equal(value, snapB[cell]);
        }
    }

    // --- Planting: a column with no tree roots a sapling on its ground ---

    /// <summary>A loaded, empty area around a column with a one-cell floor of
    /// <paramref name="floorId"/> under the root level, wide enough for the whole reach.</summary>
    private static ChunkManager FloorWorld(TreeSpecies species, int rootX, ushort floorId)
    {
        var chunks = new ChunkManager(null!);
        var reach = TreeRasterizer.ReachOf(species);
        StampedTree.LoadAround(chunks, [(rootX, RootY, RootZ), (rootX, RootY + reach.Up, RootZ)], 2 * reach.Horizontal);
        StampedTree.Fill(chunks, (rootX - reach.Horizontal, RootY - 1, RootZ - reach.Horizontal),
            (rootX + reach.Horizontal, RootY - 1, RootZ + reach.Horizontal), floorId);
        return chunks;
    }

    private static Dictionary<(int X, int Y, int Z), (ushort Id, byte State)> SnapshotReach(
        ChunkManager chunks, TreeSpecies species, int rootX)
    {
        var (min, max) = ReachBox(species, rootX);
        return StampedTree.Snapshot(chunks, min, max);
    }

    private static (ushort Id, byte State) ReadCell(ChunkManager chunks, int x, int y, int z)
    {
        Assert.True(chunks.TryGetCell(x, y, z, out var id, out var state));
        return (id, state);
    }

    [Fact]
    public void APlantedSaplingIsARootedTree()
    {
        var test = 100;
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var rootX = RootXOf(test++);
            var chunks = FloorWorld(species, rootX, OwnGround(species));

            var result = new TreeGrowthWriter().Grow(chunks, species, rootX, RootY, RootZ, 20, Seed);

            Assert.Equal(TreeGrowthStatus.Planted, result.Status);
            Assert.Equal((rootX, RootY, RootZ), (result.RootX, result.RootY, result.RootZ));
            var (id, state) = ReadCell(chunks, rootX, RootY, RootZ);
            Assert.Equal(species.WoodId, id);
            Assert.True(WoodState.IsRoot(state), $"{species.Name}: the planted cell is not a root");
            var graph = TreeGraph.FromWorld(chunks.TryGetCell, species, rootX, RootY, RootZ);
            Assert.NotNull(graph);
            Assert.Equal(1 + result.NodesAdded, graph.Count);
        }
    }

    // The ground a sapling of the species takes: its own named ground when it has one, grass otherwise
    private static ushort OwnGround(TreeSpecies species) =>
        species.Worldgen is { GroundIds.Length: > 0 } rules ? rules.GroundIds[0] : TerrainGenerator.SurfaceBlock;

    [Fact]
    public void PlantingIsDeterministic()
    {
        var test = 190;
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var rootX = RootXOf(test++);
            var a = FloorWorld(species, rootX, OwnGround(species));
            var b = FloorWorld(species, rootX, OwnGround(species));
            var writerA = new TreeGrowthWriter();
            var writerB = new TreeGrowthWriter();

            for (var call = 0; call < 2; call++)
                Assert.Equal(writerA.Grow(a, species, rootX, RootY, RootZ, 15, Seed),
                    writerB.Grow(b, species, rootX, RootY, RootZ, 15, Seed));

            var snapA = SnapshotReach(a, species, rootX);
            var snapB = SnapshotReach(b, species, rootX);
            Assert.Equal(snapA.Count, snapB.Count);
            foreach (var (cell, value) in snapA)
                Assert.Equal(value, snapB[cell]);
        }
    }
}
