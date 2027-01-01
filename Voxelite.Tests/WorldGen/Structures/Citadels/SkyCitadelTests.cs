using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures.Citadels;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures.Citadels;

/// <summary>The sky citadels (<see cref="SkyCitadels"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyCitadelTests
{
    public SkyCitadelTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    private static List<CitadelSite> Sites(int want)
    {
        var sites = new List<CitadelSite>();
        for (var r = 0; r < 8 && sites.Count < want; r++)
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == r && SkyCitadels.SiteOf(cx, cz) is { } site)
                sites.Add(site);
        Assert.True(sites.Count > 0, "no citadel found");
        return sites;
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeams()
    {
        const ushort sentinel = 1;
        var site = Sites(1)[0];
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var wrote = 0;
        var bridge = site.Bridges[0];
        // The keep and its first bridge's start, chunk by chunk
        for (var x0 = (Math.Min(site.Keep.X, bridge.FromX) - 12) & ~Chunk.SizeMask; x0 <= Math.Max(site.Keep.X, bridge.FromX) + 12; x0 += Chunk.Size)
        for (var z0 = (Math.Min(site.Keep.Z, bridge.FromZ) - 12) & ~Chunk.SizeMask; z0 <= Math.Max(site.Keep.Z, bridge.FromZ) + 12; z0 += Chunk.Size)
        for (var y0 = (site.Keep.OriginY - 2) & ~Chunk.SizeMask; y0 <= site.Keep.OriginY + site.Keep.Template.Height; y0 += Chunk.Size)
        {
            Array.Fill(blocks, sentinel);
            byte[]? state = null;
            SkyCitadels.Stamp(blocks, ref state, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var expected = sentinel;
                // Another citadel never reaches this one's keep
                var cell = SkyCitadels.CellAt(site, x0 + x, y0 + y, z0 + z);
                if (cell >= 0)
                {
                    expected = StructureCell.BlockOf(cell);
                    wrote++;
                }
                Assert.Equal(expected, blocks[Chunk.Idx(x, y, z)]);
            }
        }
        Assert.True(wrote > 0);
    }
}
