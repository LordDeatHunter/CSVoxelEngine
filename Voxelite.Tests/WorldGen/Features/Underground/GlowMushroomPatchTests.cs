using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>A Dynamic world's glow mushrooms on hand-built cave floors.</summary>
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
}
