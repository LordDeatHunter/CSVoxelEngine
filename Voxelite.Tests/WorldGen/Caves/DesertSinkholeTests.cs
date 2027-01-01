using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>Desert sinkholes (<see cref="DesertSinkholes"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DesertSinkholeTests
{
    /// <summary>The nearest few sinkholes of the default seed's Dynamic world, ring by ring of cells round the origin.</summary>
    private static List<DesertSinkholes.Site> Sites(int wanted)
    {
        var sites = new List<DesertSinkholes.Site>();
        for (var ring = 0; ring <= 40 && sites.Count < wanted; ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == ring && sites.Count < wanted && DesertSinkholes.SiteOf(cx, cz) is { } site)
                sites.Add(site);
        Assert.True(sites.Count > 0, "no desert sinkhole found");
        return sites;
    }

    private static void InDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            body();
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void TheStampWritesExactlyWhatThePointRuleSaysAcrossEverySeam() => InDynamic(() =>
    {
        var site = Sites(1)[0];
        var sand = ContentRegistry.RequireBlock("sand").Id;
        var reach = WorldFeatureConfig.DesertSinkholeMaxTunnelLength + 6;
        var kinds = new HashSet<DesertSinkholes.Kind>();
        var blocks = new ushort[Chunk.BlockCount];
        for (var x0 = (site.X - reach) & ~Chunk.SizeMask; x0 <= site.X + reach; x0 += Chunk.Size)
        for (var z0 = (site.Z - reach) & ~Chunk.SizeMask; z0 <= site.Z + reach; z0 += Chunk.Size)
        for (var y0 = site.LowestY & ~Chunk.SizeMask; y0 <= site.HighestY; y0 += Chunk.Size)
        {
            // Sand everywhere, a host every wall band replaces
            Array.Fill(blocks, sand);
            byte[]? state = null;
            DesertSinkholes.Stamp(blocks, ref state, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var cell = DesertSinkholes.CellAt(site, x0 + x, y0 + y, z0 + z);
                kinds.Add(cell.Kind);
                var expected = cell.Kind switch
                {
                    DesertSinkholes.Kind.None => sand,
                    DesertSinkholes.Kind.Air => BlockType.Air,
                    _ => cell.Block,
                };
                Assert.Equal(expected, blocks[Chunk.Idx(x, y, z)]);
            }
        }
        Assert.Contains(DesertSinkholes.Kind.Air, kinds);
        Assert.Contains(DesertSinkholes.Kind.Wall, kinds);
        Assert.Contains(DesertSinkholes.Kind.Solid, kinds);
    });
}
