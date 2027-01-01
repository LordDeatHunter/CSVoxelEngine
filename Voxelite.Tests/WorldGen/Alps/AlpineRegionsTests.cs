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

    // A verdict that a landform it reads asks back never returns (a massif's tarn once asked for the river a region dries)
    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(99)]
    public void ARegionsVerdictNeverAsksItself(int seed)
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
            for (var gx = -2; gx < 2; gx++)
                for (var gz = -2; gz < 2; gz++)
                    AlpineRegions.SiteAt(gx, gz);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    // A mountain with a body, not a fin: wider than it is tall, and still thick halfway up
    [Fact]
    public void AHornIsWiderThanItIsTall()
    {
        WithDynamic(() =>
        {
            foreach (var site in SomeSites())
            {
                var horn = site.Horns[0];
                float RiseAt(float across)
                {
                    var (x, z) = AlpineShape.WorldPoint(site, horn.Along, horn.Across + across);
                    return AlpineShape.SmoothAt(site, AlpineRegions.SpotOn(site, x, z)).Rise;
                }

                var top = RiseAt(0f);
                int WidthAt(float share) => Enumerable.Range(-400, 801).Count(across => RiseAt(across) > share * top);
                Assert.True(WidthAt(0.05f) > 1.5f * top);
                Assert.True(WidthAt(0.5f) > 0.6f * top);
            }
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
