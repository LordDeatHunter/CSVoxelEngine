using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// Cenotes (<see cref="CenoteGenerator"/>): one stands only on dry, flat jungle or savanna ground, in Dynamic worlds; its
/// pool is sealed (every water cell's sides and floor are water, sand or the stone seal, never left open); every vine hangs
/// from rock the pit leaves standing or from another vine; no tree may stand close round it; and the stamp equals the point
/// query across chunk seams.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CenoteTests
{
    public CenoteTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    private static List<CenoteGenerator.Site> Sites(int want)
    {
        var sites = new List<CenoteGenerator.Site>();
        for (var r = 0; r < 24 && sites.Count < want; r++)
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == r && CenoteGenerator.SiteOf(cx, cz) is { } site)
                sites.Add(site);
        Assert.True(sites.Count > 0, "no cenote found");
        return sites;
    }

    [Fact]
    public void ACenoteStandsOnlyOnDryFlatJungleOrSavannaGroundInDynamicWorlds()
    {
        foreach (var site in Sites(6))
        {
            Assert.True(TerrainGenerator.BiomeAt(site.X, site.Z) is Biome.Jungle or Biome.Savanna);
            Assert.Equal(RuinPlacement.HeightAt(site.X, site.Z), site.Ground);
            Assert.False(TerrainGenerator.IsWaterColumn(site.X, site.Z, site.Ground));
            Assert.InRange(site.Ground - site.WaterTop, WorldFeatureConfig.CenoteMinDepth, WorldFeatureConfig.CenoteMaxDepth);
            Assert.True(site.PoolFloor <= site.WaterTop);
        }

        WorldSeed.Apply(WorldSeed.Default);
        for (var cx = -8; cx <= 8; cx++)
        for (var cz = -8; cz <= 8; cz++)
            Assert.Null(CenoteGenerator.SiteOf(cx, cz));
    }

    [Fact]
    public void ThePoolIsSealedAndEveryVineHangsFromRockOrAVine()
    {
        foreach (var site in Sites(4))
        {
            var reach = WorldFeatureConfig.CenoteMaxRadius + 4;
            for (var x = site.X - reach; x <= site.X + reach; x++)
            for (var z = site.Z - reach; z <= site.Z + reach; z++)
            for (var y = site.PoolFloor - 1; y <= site.Ground + 3; y++)
            {
                var id = CenoteGenerator.CellAt(site, x, y, z);
                if (id == ContentRegistry.RequireBlock("water").Id)
                {
                    foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -1, 0) })
                        Assert.NotNull(CenoteGenerator.CellAt(site, x + dx, y + dy, z + dz));
                }
                if (id == ContentRegistry.RequireBlock("jungle_vine").Id)
                {
                    var above = CenoteGenerator.CellAt(site, x, y + 1, z);
                    Assert.True(above == null || above == id, $"a vine at ({x}, {y}, {z}) hangs from cut air");
                }
            }
        }
    }

    [Fact]
    public void NoTreeStandsCloseRoundACenote()
    {
        foreach (var site in Sites(4))
        {
            Assert.True(CenoteGenerator.IsNear(site.X, site.Z));
            Assert.True(CenoteGenerator.IsNear(site.X + site.Radius + WorldFeatureConfig.CenoteTreeMargin, site.Z));
            Assert.False(CenoteGenerator.IsNear(site.X + site.Radius + WorldFeatureConfig.CenoteTreeMargin + 2, site.Z));
        }
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeams()
    {
        const ushort sentinel = 1;
        var site = Sites(1)[0];
        var reach = WorldFeatureConfig.CenoteMaxRadius + 4;
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var wrote = 0;
        for (var x0 = (site.X - reach) & ~Chunk.SizeMask; x0 <= site.X + reach; x0 += Chunk.Size)
        for (var z0 = (site.Z - reach) & ~Chunk.SizeMask; z0 <= site.Z + reach; z0 += Chunk.Size)
        for (var y0 = (site.PoolFloor - 1) & ~Chunk.SizeMask; y0 <= site.Ground + 3; y0 += Chunk.Size)
        {
            Array.Fill(blocks, sentinel);
            byte[]? state = null;
            CenoteGenerator.Stamp(blocks, ref state, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var wx = x0 + x;
                var wy = y0 + y;
                var wz = z0 + z;
                var inside = Math.Abs(wx - site.X) <= reach && Math.Abs(wz - site.Z) <= reach && wy >= site.PoolFloor - 1
                             && wy <= site.Ground + 3;
                var cell = inside ? CenoteGenerator.CellAt(site, wx, wy, wz) : null;
                Assert.Equal(cell ?? sentinel, blocks[Chunk.Idx(x, y, z)]);
                if (cell != null) wrote++;
            }
        }
        Assert.True(wrote > 0);
    }
}
