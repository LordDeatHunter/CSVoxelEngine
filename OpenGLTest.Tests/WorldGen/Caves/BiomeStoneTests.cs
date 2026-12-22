using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// Each biome's own stone: no plain stone is left in the top layers of a frozen, taiga or desert column (the echo's
/// cover, which the cave palette leaves alone), the Charred province's rock reaches down to the echo band, and a
/// biome whose stone is plain stone keeps it.
/// </summary>
public sealed class BiomeStoneTests
{
    private static readonly ushort Stone = ContentRegistry.RequireBlock("stone").Id;

    // The first column within a few hundred blocks of the origin whose stored biome is the one asked for, with every
    // column of its chunk that biome too, so the whole chunk column is the biome's. The biome point query at the
    // chunk's center screens out the columns that cannot be, so only the candidates pay for a whole column.
    private static (int X, int Z)? FindColumn(Biome biome)
    {
        foreach (var (cx, cz) in ChunkColumnRings.Outward(63))
        {
            if (TerrainGenerator.BiomeAt(cx * Chunk.Size + 8, cz * Chunk.Size + 8) != biome) continue;
            var column = ColumnCache.Get(cx, cz);
            if (Array.TrueForAll(column.Biomes, b => b == biome)) return (cx * Chunk.Size + 8, cz * Chunk.Size + 8);
        }
        return null;
    }

    // The cells of the generated chunk column (x, z) from y0 up to its top, generated whole
    private static ushort[] GenerateTop(int x, int z, int depth, out int height)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        height = column.Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
        var cells = new ushort[depth + 1];
        var lastChunkY = int.MinValue;
        Chunk? chunk = null;
        for (var k = 0; k <= depth; k++)
        {
            var y = height - k;
            var chunkY = y >> Chunk.SizeShift;
            if (chunkY != lastChunkY)
            {
                chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, chunkY, z >> Chunk.SizeShift), generateBlockData: true);
                lastChunkY = chunkY;
            }
            cells[k] = chunk!.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);
        }
        return cells;
    }

    [Theory]
    [InlineData(Biome.Taiga)]
    [InlineData(Biome.Frozen)]
    [InlineData(Biome.Desert)]
    public void NoPlainStoneIsLeftUnderAColdOrDesertSurface(Biome biome)
    {
        TestContent.EnsureLoaded();
        var found = FindColumn(biome);
        Assert.True(found.HasValue, $"no {biome} chunk near the origin");
        var (x, z) = found.Value;
        var cells = GenerateTop(x, z, BiomeStone.ShallowDepth, out _);
        Assert.DoesNotContain(Stone, cells);
    }

    [Fact]
    public void AForestKeepsItsPlainStone()
    {
        TestContent.EnsureLoaded();
        Assert.False(BiomeStone.RuleOf(Biome.Forest, 10, out _, out _));
        var found = FindColumn(Biome.Forest);
        Assert.True(found.HasValue);
        var (x, z) = found.Value;
        var cells = GenerateTop(x, z, BiomeStone.ShallowDepth + 8, out _);
        Assert.Contains(Stone, cells);
    }

    [Fact]
    public void TheCharredCrustReachesTheEchoBandAndTheShallowRuleCoversTheEchoCover()
    {
        TestContent.EnsureLoaded();
        Assert.True(BiomeStone.RuleOf(Biome.Charred, 40, out var charred, out var bottom));
        Assert.True(bottom <= WorldGenerationConfig.CaveEchoBottomY);
        Assert.Equal(TerrainGenerator.CharredStoneBlock, charred.Stone);

        // The shallow rule reaches at least as deep as the echo's deepest cover, so no plain band is left between them
        Assert.True(BiomeStone.RuleOf(Biome.Taiga, 40, out _, out var taigaBottom));
        Assert.True(40 - taigaBottom >= WorldGenerationConfig.CaveEchoCoverBlocks + WorldGenerationConfig.CaveEchoCoverJitterBlocks);
    }
}
