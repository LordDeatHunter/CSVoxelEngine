using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>The great sky landmasses.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyLandmassTests
{
    public SkyLandmassTests() => TestContent.EnsureLoaded();

    private static List<SkyIsland> Landmasses(int cells)
    {
        var found = new List<SkyIsland>();
        for (var gx = -cells; gx <= cells; gx++)
        for (var gz = -cells; gz <= cells; gz++)
            if (SkyLandmasses.TryGetLandmass(gx, gz, out var landmass)) found.Add(landmass);
        return found;
    }

    private static SkyIsland Biggest()
    {
        var best = default(SkyIsland);
        foreach (var landmass in Landmasses(6))
            if (landmass.Radius > best.Radius) best = landmass;
        Assert.True(best.IsLandmass, "no landmass near the origin");
        return best;
    }

    [Fact]
    public void TheStampOfTwoNeighboringChunksEqualsThePointQuery()
    {
        var landmass = Biggest();
        var x0 = ((int)MathF.Floor(landmass.CenterX) >> Chunk.SizeShift) * Chunk.Size;
        var z0 = ((int)MathF.Floor(landmass.CenterZ) >> Chunk.SizeShift) * Chunk.Size;
        var y0 = (landmass.BaseY >> Chunk.SizeShift) * Chunk.Size;

        var written = 0;
        for (var half = -1; half <= 0; half++)
        {
            var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
            var chunkX0 = x0 + half * Chunk.Size;
            SkyIslandGenerator.Stamp(blocks, chunkX0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var expected = SkyIslandGenerator.BlockAt(chunkX0 + x, y0 + y, z0 + z);
                Assert.Equal(expected, blocks[Chunk.Idx(x, y, z)]);
                if (expected != BlockType.Air) written++;
            }
        }

        Assert.True(written > 0, "the sampled chunks hold no landmass");
    }
}
