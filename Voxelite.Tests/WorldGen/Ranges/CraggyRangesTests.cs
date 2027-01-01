using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Passages;
using VoxelEngine.WorldGen.Prows;
using VoxelEngine.WorldGen.Ranges;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>The craggy ranges' rules (<see cref="CraggyRanges"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CraggyRangesTests
{
    private const int CellSpan = 7;

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<CraggyRangeSite> Sites()
    {
        var sites = new List<CraggyRangeSite>();
        for (var gx = -CellSpan; gx < CellSpan; gx++)
        for (var gz = -CellSpan; gz < CellSpan; gz++)
            if (CraggyRanges.SiteAt(gx, gz) is { } site) sites.Add(site);
        Assert.NotEmpty(sites);
        return sites;
    }

    private static CraggyColumn At(float x, float z)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        ocean = MathF.Max(ocean, BiomeClassifier.PreIslandOceanWeight(x, z));
        return CraggyRanges.Sample(x, z, new CraggyClimate(ocean, desert, BiomeClassifier.WetlandWeight(x, z, ocean), biome));
    }

    private static int GroundAt(int x, int z) =>
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift).Heights[Index(x, z)];

    private static int Index(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

    // Columns all over a range's box, from its middle out past its foot
    private static IEnumerable<(int X, int Z)> Columns(CraggyRangeSite site, int step)
    {
        var reach = (int)(site.Reach * 1.1f);
        for (var dx = -reach; dx <= reach; dx += step)
        for (var dz = -reach; dz <= reach; dz += step)
            yield return ((int)site.X + dx, (int)site.Z + dz);
    }

    [Fact]
    public void ChunksMeetWithoutASeamAndTheProbeSeesTheSameGround()
    {
        WithDynamic(() =>
        {
            var met = 0;
            foreach (var site in Sites().Take(6))
            foreach (var (x, z) in Columns(site, 23))
            {
                // The body alone: water, a ravine's rim, a waterfall or a cliff prow has its own say in the column on the foot
                var column = At(x, z);
                if (column.Fade < 1f || TerrainGenerator.IsWaterColumn(x, z, GroundAt(x, z))) continue;
                var land = TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _);
                if (land != column.Target) continue;
                // The whole chunk's columns, the edge ones too, stand where the column asked alone says
                if (GroundAt(x, z) != (int)land) continue;
                met++;
                for (var side = 0; side < 2; side++)
                {
                    var nx = side == 0 ? x | Chunk.SizeMask : x;
                    var nz = side == 1 ? z | Chunk.SizeMask : z;
                    // A mountain passage's cutting has its own floor there
                    if (MountainPassages.Meets(nx, nz, nx, nz)) continue;
                    if (At(nx, nz) is { Fade: >= 1f } edge
                        && !CliffProwSites.Meets(nx, nz, nx, nz)
                        && TerrainGenerator.LandHeight(nx, nz, out _, out _, out _, out _) == edge.Target
                        && !TerrainGenerator.IsWaterColumn(nx, nz, GroundAt(nx, nz)))
                        Assert.InRange(GroundAt(nx, nz), (int)edge.Target - 1, (int)edge.Target + 1);
                }
            }
            Assert.True(met > 0);
        });
    }
}
