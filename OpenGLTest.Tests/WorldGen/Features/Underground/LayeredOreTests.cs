using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>
/// The progression deposits (<see cref="LayeredOres"/>): each lies only inside its Y band, replaces only stone, its
/// stamp equals its point query, and it follows the world seed.
/// </summary>
[Collection("Worldgen seed")]
public sealed class LayeredOreTests
{
    public LayeredOreTests() => TestContent.EnsureLoaded();

    public static TheoryData<int> Deposits()
    {
        TestContent.EnsureLoaded();
        var data = new TheoryData<int>();
        for (var i = 0; i < LayeredOres.All.Length; i++)
            data.Add(i);
        return data;
    }

    [Theory]
    [MemberData(nameof(Deposits))]
    public void StampOnlyReplacesStoneAndEqualsThePointQuery(int index)
    {
        var ore = LayeredOres.All[index];
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        // The chunk holding the band's top (the lattice stamps whole, grid-aligned chunks)
        var y0 = (ore.MaxY >> Chunk.SizeShift) << Chunk.SizeShift;
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var oreCells = 0;
        for (var x0 = 0; x0 < 128; x0 += Chunk.Size)
        for (var z0 = 0; z0 < 128; z0 += Chunk.Size)
        {
            Array.Fill(blocks, stone);
            blocks[Chunk.Idx(1, 1, 1)] = dirt;
            ore.Stamp(blocks, x0, y0, z0, null);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var got = blocks[Chunk.Idx(x, y, z)];
                if (x == 1 && y == 1 && z == 1) { Assert.Equal(dirt, got); continue; }
                Assert.Equal(ore.HasOre(x0 + x, y0 + y, z0 + z) ? ore.OreBlock : stone, got);
                if (got == ore.OreBlock) oreCells++;
            }
        }
        Assert.True(oreCells > 0);
    }

    [Theory]
    [MemberData(nameof(Deposits))]
    public void NothingOutsideItsBand(int index)
    {
        var ore = LayeredOres.All[index];
        for (var x = 0; x < 64; x++)
        for (var z = 0; z < 64; z++)
        {
            Assert.False(ore.HasOre(x, ore.MaxY + 1, z));
            Assert.False(ore.HasOre(x, ore.MinY - 1, z));
        }
    }

    [Theory]
    [MemberData(nameof(Deposits))]
    public void TheDepositsFollowTheWorldSeed(int index)
    {
        var ore = LayeredOres.All[index];
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            var first = Cells(ore);
            WorldSeed.Apply(WorldSeed.Default + 7);
            Assert.False(first.SetEquals(Cells(ore)));
            WorldSeed.Apply(WorldSeed.Default);
            Assert.True(first.SetEquals(Cells(ore)));
            Assert.NotEmpty(first);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static HashSet<(int, int, int)> Cells(BandedOre ore)
    {
        var set = new HashSet<(int, int, int)>();
        for (var x = 0; x < 64; x++)
        for (var z = 0; z < 64; z++)
        for (var y = Math.Max(ore.MinY, ore.MaxY - 32); y <= ore.MaxY; y++)
            if (ore.HasOre(x, y, z)) set.Add((x, y, z));
        return set;
    }
}
