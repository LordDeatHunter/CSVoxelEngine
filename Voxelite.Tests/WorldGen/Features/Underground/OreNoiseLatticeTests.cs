using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>The shared ore and pocket lattice (<see cref="OreNoiseLattice"/>, PERF_TODO G3).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OreNoiseLatticeTests
{
    // 2x2x2 chunk origins spanning negative coordinates and all three face seams
    private static readonly int[] SeamX = { -16, 0 };
    private static readonly int[] SeamY = { -32, -16 };
    private static readonly int[] SeamZ = { -16, 0 };

    public OreNoiseLatticeTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AdjacentChunksAgreeWithThePointQueryAcrossEverySeam()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        AssertStampMatchesPointQuery(MalachiteGenerator.Stamp, MalachiteGenerator.HasOre,
            MalachiteGenerator.OreBlock, stone, "malachite");
        AssertStampMatchesPointQuery(CoalGenerator.Stamp, CoalGenerator.HasOre,
            CoalGenerator.OreBlock, stone, "coal");

        // Hematite's ceiling runs through chunk c, so the volume straddles it; a wider footprint
        // keeps the rare ore present in it
        var c = (WorldGenerationConfig.HematiteMaxY >> 4) << 4;
        int[] wide = { -32, -16, 0, 16 };
        AssertStampMatchesPointQuery(HematiteGenerator.Stamp, HematiteGenerator.HasOre,
            HematiteGenerator.OreBlock, stone, "hematite",
            seamX: wide, seamY: new[] { c - 16, c }, seamZ: wide);
    }

    private static void AssertStampMatchesPointQuery(Action<ushort[], int, int, int> stamp,
        Func<int, int, int, bool> hasOre, ushort ore, ushort stone, string name,
        int[]? seamX = null, int[]? seamY = null, int[]? seamZ = null)
    {
        var oreCells = 0;
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        foreach (var x0 in seamX ?? SeamX)
        foreach (var y0 in seamY ?? SeamY)
        foreach (var z0 in seamZ ?? SeamZ)
        {
            Array.Fill(blocks, stone);
            stamp(blocks, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var isOre = blocks[Chunk.Idx(x, y, z)] == ore;
                if (isOre) oreCells++;
                if (isOre == hasOre(x0 + x, y0 + y, z0 + z)) continue;
                Assert.Fail($"{name}: the stamp and the point query disagree at ({x0 + x}, {y0 + y}, {z0 + z})");
            }
        }

        Assert.True(oreCells > 0, $"no {name} in the seam volume, so the comparison proves nothing");
    }

    [Fact]
    public void TheFieldIsAPureFunctionOfTheSeed()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            var first = StampedOre();

            WorldSeed.Apply(WorldSeed.Default + 7);
            var other = StampedOre();
            Assert.False(first.SetEquals(other), "another seed laid exactly the same ore");

            WorldSeed.Apply(WorldSeed.Default);
            var again = StampedOre();
            Assert.True(first.SetEquals(again), "the same seed laid different ore");
            Assert.NotEmpty(first);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    /// <summary>The malachite, coal and hematite cells stamped into the seam chunks, filled with stone.</summary>
    private static HashSet<(int x, int y, int z, ushort ore)> StampedOre()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var cells = new HashSet<(int x, int y, int z, ushort ore)>();
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        foreach (var x0 in SeamX)
        foreach (var y0 in SeamY)
        foreach (var z0 in SeamZ)
        {
            Array.Fill(blocks, stone);
            MalachiteGenerator.Stamp(blocks, x0, y0, z0);
            CoalGenerator.Stamp(blocks, x0, y0, z0);
            HematiteGenerator.Stamp(blocks, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var id = blocks[Chunk.Idx(x, y, z)];
                if (id != stone) cells.Add((x0 + x, y0 + y, z0 + z, id));
            }
        }
        return cells;
    }
}
