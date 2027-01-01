using System;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RockSaltTests
{
    private const int Height = 6;

    public RockSaltTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    // A chunk column at a fixed height whose soil is stripped in every other column, forest throughout
    private static ColumnData Column(Func<int, byte> dirtDepth)
    {
        var count = Chunk.Size * Chunk.Size;
        return new ColumnData(Enumerable.Repeat(Height, count).ToArray(),
            Enumerable.Range(0, count).Select(dirtDepth).ToArray(), new float[count], new float[count]);
    }

    [Fact]
    public void TheStampEqualsThePointQueryAndReplacesOnlyStone()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        var column = Column(i => (byte)(i % 2 == 0 ? 0 : 2));
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var salted = 0;
        for (var x0 = 0; x0 < 256; x0 += Chunk.Size)
        for (var z0 = 0; z0 < 256; z0 += Chunk.Size)
        {
            Array.Fill(blocks, stone);
            // A cell at the very top of a bare column that is not stone (a cave, a boulder) is left alone
            blocks[Chunk.Idx(0, Height, 0)] = dirt;
            RockSaltGenerator.Stamp(blocks, column, x0, 0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var got = blocks[Chunk.Idx(x, y, z)];
                if (x == 0 && y == Height && z == 0) { Assert.Equal(dirt, got); continue; }
                var i = (x << Chunk.SizeShift) | z;
                var salt = RockSaltGenerator.HasSalt(x0 + x, y, z0 + z, Biome.Forest, Height, column.DirtDepth[i]);
                Assert.Equal(salt ? RockSaltGenerator.SaltBlock : stone, got);
                if (salt) salted++;
            }
        }
        Assert.True(salted > 0);
    }
}
