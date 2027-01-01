using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky.Homes;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky.Homes;

/// <summary>Where the sky people's homes stand (<see cref="SkyHomes"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyHomesTests
{
    private const int Cells = 2;

    public SkyHomesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    private static List<SkyHomeSite> Homes()
    {
        var sites = new List<SkyHomeSite>();
        for (var cx = -Cells; cx < Cells; cx++)
        for (var cz = -Cells; cz < Cells; cz++)
            if (SkyHomes.HomeOf(cx, cz) is { } site) sites.Add(site);
        return sites;
    }

    private static List<SkyHomeSite> Hamlets()
    {
        var sites = new List<SkyHomeSite>();
        for (var cx = -1; cx < 1; cx++)
        for (var cz = -1; cz < 1; cz++)
            if (SkyHomes.HamletOf(cx, cz) is { } site) sites.Add(site);
        return sites;
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeams()
    {
        const ushort sentinel = 1;
        var blocks = new ushort[Chunk.BlockCount];
        foreach (var site in new[] { Hamlets()[0], Homes()[0] })
        {
            var wrote = 0;
            for (var x0 = (site.MinX & ~Chunk.SizeMask) - Chunk.Size; x0 <= site.MaxX + Chunk.Size; x0 += Chunk.Size)
            for (var z0 = (site.MinZ & ~Chunk.SizeMask) - Chunk.Size; z0 <= site.MaxZ + Chunk.Size; z0 += Chunk.Size)
            for (var y0 = (site.MinY & ~Chunk.SizeMask) - Chunk.Size; y0 <= site.MaxY + Chunk.Size; y0 += Chunk.Size)
            {
                Array.Fill(blocks, sentinel);
                byte[]? state = null;
                SkyHomes.Stamp(blocks, ref state, x0, y0, z0);
                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var i = Chunk.Idx(x, y, z);
                    var cell = SkyHomes.CellAt(x0 + x, y0 + y, z0 + z);
                    if (cell >= 0) wrote++;
                    Assert.Equal(cell >= 0 ? StructureCell.BlockOf(cell) : sentinel, blocks[i]);
                    Assert.Equal(cell >= 0 ? StructureCell.StateOf(cell) : 0, state?[i] ?? 0);
                }
            }
            Assert.True(wrote > 0);
        }
    }
}
