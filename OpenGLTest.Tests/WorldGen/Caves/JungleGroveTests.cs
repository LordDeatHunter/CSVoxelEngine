using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>The jungle groves' rules over a generated site (Dynamic, the profile that digs them).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class JungleGroveTests : IDisposable
{
    // The jungle the docs film (visual-examples/jungle.json): a grove search starts there
    private const int JungleX = 4004, JungleZ = 811;

    private readonly ITestOutputHelper _output;

    public JungleGroveTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static JungleGroveSite Nearest()
    {
        Assert.True(JungleGroves.TryFindNearest(JungleX, JungleZ, JungleGroveConfig.LocateRings, out var site),
            "no grove near the jungle");
        return site;
    }

    [Fact]
    public void AGrovesCavesAreTheJungleEchoAlikeFromThePointQueryAndTheChunkMap()
    {
        var site = Nearest();
        var center = ColumnCache.Get(site.CenterX >> Chunk.SizeShift, site.CenterZ >> Chunk.SizeShift);
        var ci = ((site.CenterX & Chunk.SizeMask) << Chunk.SizeShift) | (site.CenterZ & Chunk.SizeMask);
        Assert.Equal(CaveBiome.JungleEcho, CaveBiomes.At(site.CenterX, site.FloorY + 2, site.CenterZ, center.Biomes[ci], center.Heights[ci]));

        // The chunks across the shell's edge along x, where the grove's cells meet the caves round it
        var map = new CaveBiomeMap();
        var edgeX = site.CenterX + (int)site.RadiusX;
        int inside = 0, outside = 0;
        for (var cx = (edgeX >> Chunk.SizeShift) - 1; cx <= (edgeX >> Chunk.SizeShift) + 1; cx++)
        for (var cy = (site.FloorY >> Chunk.SizeShift) - 1; cy <= (site.FloorY >> Chunk.SizeShift) + 1; cy++)
        {
            var cz = site.CenterZ >> Chunk.SizeShift;
            var column = ColumnCache.Get(cx, cz);
            int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
            var any = CaveBiomes.Fill(map, column, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = (x << Chunk.SizeShift) | z;
                var expected = CaveBiomes.At(x0 + x, y0 + y, z0 + z, column.Biomes[i], column.Heights[i]);
                var actual = any ? (CaveBiome)map.Cells[Chunk.Idx(x, y, z)] : CaveBiome.Plain;
                if (actual != expected)
                    Assert.Fail($"the map and the point query disagree at ({x0 + x}, {y0 + y}, {z0 + z}): {actual} vs {expected}");
                if (site.InEcho(x0 + x, y0 + y, z0 + z)) inside++;
                else outside++;
            }
        }
        Assert.True(inside > 0 && outside > 0, "the sample never crossed the grove's edge");
    }
}
