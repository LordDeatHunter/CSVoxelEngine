using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Hell;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Hell;

/// <summary>Hell's flora (L-9).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class HellFloraTests : IDisposable
{
    private const int Volume = Chunk.Size * Chunk.Size * Chunk.Size;

    private static readonly HellBiome[] AllBiomes = Enum.GetValues<HellBiome>();

    public HellFloraTests()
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

    private static int LayerTop(int layer) => HellLayers.Top(layer);

    private static bool IsPlant(ushort block) =>
        block != BlockType.Air && AllBiomes.Any(b => HellBiomes.Palette(b).GroundPlant == block);

    private static bool IsFlora(ushort block) => block == HellFlora.VineBlock || IsPlant(block);

    /// <summary>A chunk column wholly in <paramref name="biome"/> (at every cell) in <paramref name="layer"/>.</summary>
    private static (int Cx, int Cz) ColumnIn(HellBiome biome, int layer, int skip = 0)
    {
        for (var cx = -160; cx <= 160; cx += 5)
        for (var cz = -160; cz <= 160; cz += 7)
        {
            if (HellBiomes.AtLayer(cx * Chunk.Size, layer, cz * Chunk.Size) != biome) continue;
            // Two opposite corners do not decide the interior of a 3D-noise biome field.
            var all = true;
            for (var x = 0; x < Chunk.Size && all; x++)
            for (var z = 0; z < Chunk.Size && all; z++)
                all = HellBiomes.AtLayer(cx * Chunk.Size + x, layer, cz * Chunk.Size + z) == biome;
            if (!all) continue;
            if (skip-- > 0) continue;
            return (cx, cz);
        }

        throw new InvalidOperationException($"no {biome} chunk column in layer {layer}");
    }

    [Fact]
    public void TheStampEqualsThePointQueryWithTheFloraInPlace()
    {
        var blocks = new ushort[Volume];
        var floraSeen = new HashSet<ushort>();
        foreach (var biome in AllBiomes)
        {
            var (cx, cz) = ColumnIn(biome, 0, skip: 1);
            var top = LayerTop(0);
            var compared = 0;
            for (var cy = (top - HellLayers.PocketHeight(0) + 1) >> Chunk.SizeShift; cy <= top >> Chunk.SizeShift && compared < 2; cy++)
            {
                int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
                HellGenerator.Stamp(blocks, x0, y0, z0);
                if (!blocks.Any(IsFlora) && HellBiomes.Palette(biome).VineRate > 0) continue;
                compared++;

                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var block = blocks[Chunk.Idx(x, y, z)];
                    Assert.Equal(HellGenerator.BlockAt(x0 + x, y0 + y, z0 + z), block);
                    if (IsFlora(block)) floraSeen.Add(block);
                }
            }
        }

        Assert.Contains(HellFlora.VineBlock, floraSeen);
        Assert.True(floraSeen.Count(IsPlant) >= 2, "the compared chunks hold fewer than two kinds of plant");
    }

    /// <summary>Every hell tree rooted over the given chunk columns' tree cells in the first layers.</summary>
    private static List<(TreeBatches.TreeShape Tree, int CellX, int CellZ, int Layer)> TreesOver(HellBiome biome, int columns)
    {
        var trees = new List<(TreeBatches.TreeShape, int, int, int)>();
        for (var layer = 0; layer < 2; layer++)
        for (var c = 0; c < columns; c++)
        {
            var (cx, cz) = ColumnIn(biome, layer, c);
            for (var tx = HellTrees.CellOf(cx * Chunk.Size); tx <= HellTrees.CellOf(cx * Chunk.Size + Chunk.Size - 1); tx++)
            for (var tz = HellTrees.CellOf(cz * Chunk.Size); tz <= HellTrees.CellOf(cz * Chunk.Size + Chunk.Size - 1); tz++)
                if (HellTrees.TreeOf(tx, tz, layer) is { } tree)
                    trees.Add((tree, tx, tz, layer));
        }
        return trees;
    }

    [Fact]
    public void ATreeIsTheSameWhicheverChunkStampsItAndAcrossACacheReset()
    {
        // A tree crossing a chunk seam vertically: its cells come from two or more chunks
        var (tree, tx, tz, layer) = TreesOver(HellBiome.FungalGrove, 6)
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

        Assert.Equal(expected.OrderBy(e => e.Key), stamped.OrderBy(e => e.Key));

        // A pure function of its cell: regrown from nothing after the cache is dropped, it matches
        WorldSeed.Apply(WorldSeed.Default);
        var regrown = HellTrees.TreeOf(tx, tz, layer);
        Assert.NotNull(regrown);
        Assert.NotSame(tree, regrown);
        Assert.Equal(tree.Cells, regrown.Cells);
    }
}
