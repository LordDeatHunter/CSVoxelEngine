using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>
/// A Dynamic world's glow mushrooms on hand-built cave floors: the stamp writes exactly the cells the point query
/// admits, so neighboring chunks agree at their seam; mushrooms gather in patches; a patch covers one floor, not the
/// floors above and below it; the fungal caves hold far more than the crystal ones and the magma-touched deep none.
/// </summary>
public sealed class GlowMushroomPatchTests
{
    private const int Size = Chunk.Size;
    private const int FloorY = 4;     // the floor rock's local y; the mushroom cell is one above
    private const int CeilingY = 12;
    private const int Span = 16;      // chunks across the test cave, each way

    public GlowMushroomPatchTests() => TestContent.EnsureLoaded();

    private static ColumnData DeepColumn()
    {
        var heights = new int[Size * Size];
        Array.Fill(heights, 400);
        return new ColumnData(heights, new byte[heights.Length], new float[heights.Length], new float[heights.Length]);
    }

    private static CaveBiomeMap MapOf(CaveBiome biome)
    {
        var map = new CaveBiomeMap();
        Array.Fill(map.Cells, (byte)biome);
        map.Recount();
        return map;
    }

    // One chunk of a wide flat cave: rock up to the floor, air to the ceiling, rock above
    private static ushort[] CaveChunk()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var blocks = new ushort[Chunk.BlockCount];
        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
        for (var z = 0; z < Size; z++)
            blocks[Chunk.Idx(x, y, z)] = y <= FloorY || y >= CeilingY ? stone : BlockType.Air;
        return blocks;
    }

    // Every mushroom of a Span x Span chunk cave of one biome whose chunks sit at chunk y `cy`, as world (x, z)
    private static HashSet<(int X, int Z)> Grow(CaveBiome biome, int cy)
    {
        var column = DeepColumn();
        var map = MapOf(biome);
        var found = new HashSet<(int, int)>();
        for (var cx = 0; cx < Span; cx++)
        for (var cz = 0; cz < Span; cz++)
        {
            var blocks = CaveChunk();
            GlowMushroomGenerator.StampPatches(blocks, column, map, cx * Size, cy * Size, cz * Size);
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
                if (blocks[Chunk.Idx(x, FloorY + 1, z)] == GlowMushroomGenerator.MushroomBlock)
                    found.Add((cx * Size + x, cz * Size + z));
        }
        return found;
    }

    [Fact]
    public void TheStampWritesExactlyWhatThePointQueryAdmitsOnBothSidesOfEverySeam()
    {
        var grown = Grow(CaveBiome.Fungal, 0);
        Assert.NotEmpty(grown);
        for (var x = 0; x < Span * Size; x++)
        for (var z = 0; z < Span * Size; z++)
            Assert.Equal(GlowMushroomPatches.Has(x, FloorY + 1, z, CaveBiome.Fungal), grown.Contains((x, z)));
    }

    [Fact]
    public void MushroomsGatherInPatches()
    {
        var grown = Grow(CaveBiome.Fungal, 0);
        var floorCells = Span * Size * Span * Size;
        var overall = (double)grown.Count / floorCells;

        var beside = 0;
        var tried = 0;
        foreach (var (x, z) in grown)
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                tried++;
                if (grown.Contains((x + dx, z + dz))) beside++;
            }
        var besideShare = (double)beside / tried;
        Assert.True(besideShare > 4 * overall,
            $"a mushroom's neighbors hold one {besideShare:P1} of the time against {overall:P1} anywhere: no patches");
        // And most of the floor is bare
        Assert.True(overall < 0.25, $"{overall:P1} of the floor holds a mushroom");
    }

    [Fact]
    public void APatchCoversOneFloorNotTheFloorsAboveAndBelowIt()
    {
        // Two floors a patch cell's height apart: a patch is centered on one of them, so the two do not repeat
        var lower = Grow(CaveBiome.Fungal, 0);
        var upper = Grow(CaveBiome.Fungal, CaveLifeConfig.MushroomPatchCellHeight / Size + 1);
        Assert.NotEmpty(lower);
        Assert.NotEmpty(upper);
        var both = 0;
        foreach (var cell in lower)
            if (upper.Contains(cell)) both++;
        Assert.True(both < Math.Min(lower.Count, upper.Count) / 2,
            $"{both} columns hold a mushroom on both floors of {lower.Count} and {upper.Count}");
    }

    [Fact]
    public void FungalCavesHoldFarMoreThanCrystalCavesAndTheMagmaDeepNone()
    {
        var fungal = Grow(CaveBiome.Fungal, 0).Count;
        var crystal = Grow(CaveBiome.Crystal, 0).Count;
        Assert.True(fungal > 3 * crystal, $"fungal {fungal}, crystal {crystal}");
        Assert.Empty(Grow(CaveBiome.MagmaDeep, 0));
    }
}
