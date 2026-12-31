using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Alps;
using VoxelEngine.WorldGen.Ranges;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Alps;

/// <summary>The alpine regions' rules (<see cref="AlpineRegions"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class AlpineRegionsTests
{
    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<AlpineSite> SomeSites()
    {
        var sites = (from gx in Enumerable.Range(-2, 4)
            from gz in Enumerable.Range(-2, 4)
            select AlpineRegions.SiteAt(gx, gz)).OfType<AlpineSite>().Take(2).ToList();
        Assert.NotEmpty(sites);
        return sites;
    }

    private static CraggyColumn At(float x, float z) => AlpineRegions.Sample(x, z, 40f, CraggyClimate.At(x, z));

    private static int GroundAt(float x, float z)
    {
        var (bx, bz) = ((int)MathF.Floor(x), (int)MathF.Floor(z));
        return ColumnCache.Get(bx >> Chunk.SizeShift, bz >> Chunk.SizeShift)
            .Heights[((bx & Chunk.SizeMask) << Chunk.SizeShift) | (bz & Chunk.SizeMask)];
    }

    [Fact]
    public void ARegionIsTheSameWhateverOrderItIsAskedIn()
    {
        WithDynamic(() =>
        {
            var columns = SomeSites().SelectMany(s =>
                from dx in Enumerable.Range(-15, 31)
                from dz in Enumerable.Range(-15, 31)
                select (X: s.X + dx * 53f, Z: s.Z + dz * 53f)).ToList();
            var forward = columns.Select(c => At(c.X, c.Z)).ToList();
            Assert.Contains(forward, c => c.Exists);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = columns.Count - 1; i >= 0; i--)
                Assert.Equal(forward[i], At(columns[i].X, columns[i].Z));
        });
    }

    [Fact]
    public void ATrailIsWalkedToItsTopByStepsOfOneBlock()
    {
        WithDynamic(() =>
        {
            var trails = SomeSites().SelectMany(s => s.Trails).ToList();
            Assert.NotEmpty(trails);
            foreach (var nodes in trails.Select(t => t.Nodes))
                for (var i = 1; i < nodes.Length; i++)
                {
                    var (a, b) = (nodes[i - 1], nodes[i]);
                    var steps = (int)MathF.Ceiling(2f * MathF.Max(MathF.Abs(b.X - a.X), MathF.Abs(b.Z - a.Z)));
                    var last = GroundAt(a.X, a.Z);
                    for (var s = 1; s <= steps; s++)
                    {
                        var ground = GroundAt(MathUtils.Lerp(a.X, b.X, s / (float)steps), MathUtils.Lerp(a.Z, b.Z, s / (float)steps));
                        Assert.InRange(ground - last, -1, 1);
                        last = ground;
                    }
                }
        });
    }
}
