using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>The sky biomes and their flora (L-13).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyBiomeTests : IDisposable
{
    // The biomes of a Legacy world's sky, the one these rules are about; the balancing stones are SkyGroundTests'
    private static readonly SkyBiome[] AllBiomes = [SkyBiome.Meadow, SkyBiome.FrostHighland];

    public SkyBiomeTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    /// <summary>The first <paramref name="count"/> islands of <paramref name="biome"/> a ring scan of island
    /// cells finds around the origin that wear the biome's own palette (not a lake island's or an orchard's).</summary>
    private static List<SkyIsland> IslandsOf(SkyBiome biome, int count)
    {
        var found = new List<SkyIsland>();
        for (var ring = 0; ring < 160 && found.Count < count; ring++)
        for (var gx = -ring; gx <= ring; gx++)
        for (var gz = -ring; gz <= ring; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring || found.Count >= count) continue;
            if (LegacySkyIslands.TryGetIsland(gx, gz, out var island) && SkyBiomes.OfIsland(island) == biome
                && SkyBiomes.PaletteOfColumn(island, island.CenterX, island.CenterZ) == SkyBiomes.Palette(biome))
                found.Add(island);
        }

        Assert.True(found.Count == count, $"only {found.Count} {biome} islands found");
        return found;
    }

    /// <summary>The trees rooted in the tree cells over <paramref name="island"/>'s footprint.</summary>
    private static List<(TreeBatches.TreeShape Tree, int Cx, int Cz)> TreesOn(SkyIsland island)
    {
        var trees = new List<(TreeBatches.TreeShape, int, int)>();
        var r = (int)MathF.Ceiling(island.Radius);
        for (var cx = SkyTrees.CellOf((int)island.CenterX - r); cx <= SkyTrees.CellOf((int)island.CenterX + r); cx++)
        for (var cz = SkyTrees.CellOf((int)island.CenterZ - r); cz <= SkyTrees.CellOf((int)island.CenterZ + r); cz++)
            foreach (var tree in SkyTrees.TreesOf(cx, cz))
                trees.Add((tree, cx, cz));
        return trees;
    }

    [Fact]
    public void ATreeIsTheSameWhicheverChunkStampsItAndAcrossACacheReset()
    {
        foreach (var biome in AllBiomes)
        {
            // A tree crossing a chunk seam vertically: its cells come from two chunks
            var (tree, cx, cz) = IslandsOf(biome, 14).SelectMany(TreesOn)
                .First(t => t.Tree.MinY >> Chunk.SizeShift != t.Tree.MaxY >> Chunk.SizeShift);
            var expected = tree.Cells.ToDictionary(c => (c.X, c.Y, c.Z), c => (c.Block, c.State));

            var stamped = new Dictionary<(int, int, int), (ushort, byte)>();
            var x0 = tree.X >> Chunk.SizeShift << Chunk.SizeShift;
            var z0 = tree.Z >> Chunk.SizeShift << Chunk.SizeShift;
            for (var cy = tree.MinY >> Chunk.SizeShift; cy <= tree.MaxY >> Chunk.SizeShift; cy++)
            {
                var chunk = new Chunk(null!, new Vector3(x0 >> Chunk.SizeShift, cy, z0 >> Chunk.SizeShift), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                var state = chunk.StateArray;
                Assert.NotNull(state);
                foreach (var c in tree.Cells)
                {
                    if (c.Y >> Chunk.SizeShift != cy) continue;
                    var index = Chunk.Idx(c.X - x0, c.Y - cy * Chunk.Size, c.Z - z0);
                    stamped[(c.X, c.Y, c.Z)] = (chunk.Storage.Get(index), state[index]);
                }
            }

            // A ruin on the island may stand where a tree does, and owns those cells
            foreach (var key in expected.Keys.ToList())
                if (RuinPlacement.SkyRuinOwns(key.Item1, key.Item2, key.Item3))
                {
                    expected.Remove(key);
                    stamped.Remove(key);
                }
            Assert.Equal(expected.OrderBy(e => e.Key), stamped.OrderBy(e => e.Key));

            // A pure function of its cell: regrown from nothing after the cache is dropped, it matches
            WorldSeed.Apply(WorldSeed.Default);
            var regrown = Assert.Single(SkyTrees.TreesOf(cx, cz));
            Assert.NotSame(tree, regrown);
            Assert.Equal(tree.Cells, regrown.Cells);
        }
    }
}
