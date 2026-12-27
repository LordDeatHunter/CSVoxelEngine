using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Uplands;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Uplands;

/// <summary>
/// Lifted land (<see cref="LiftedLand"/>): the term is the exact identity off every block and wherever its fade is 0,
/// the blocks are a regular sight on grass land, about half tilt steeply within the configured band, their rims stand
/// as steep steps over the land round them whose rock face leans out over a run that stays within its band, varies
/// smoothly along the wall and falls off monotonically from the rim, and a rim column keeps only a thin lip of soil
/// while the face below it is bare rock.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LiftedLandTests(ITestOutputHelper output)
{
    private const int Extent = 3000;

    private static void WithDynamicSeed(Action body)
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            body();
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    private static (int Height, int Bed, int Water, int Dirt) Column(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return (column.Heights[i], column.Bed[i], column.WaterLevel[i], column.DirtDepth[i]);
    }

    [Fact]
    public void TheTermIsTheIdentityOffEveryBlockAndWhereItsFadeIsZero()
    {
        WithDynamicSeed(() =>
        {
            int off = 0, on = 0;
            for (var x = -Extent; x <= Extent; x += 7)
            for (var z = -Extent; z <= Extent; z += 11)
            {
                var height = 17.37f + (x & 15);
                // Full desert, ocean, wetland or range weight: no lift anywhere
                Assert.Equal(height, LiftedLand.Apply(x, z, height, 0f, 1f, 0f, 0f));
                Assert.Equal(height, LiftedLand.Apply(x, z, height, 1f, 0f, 0f, 0f));
                Assert.Equal(height, LiftedLand.Apply(x, z, height, 0f, 0f, 1f, 0f));
                Assert.Equal(height, LiftedLand.Apply(x, z, height, 0f, 0f, 0f, 1f));
                var lift = LiftedLand.LiftAt(x, z, out _);
                if (lift > 0f)
                {
                    on++;
                    Assert.True(LiftedLand.Apply(x, z, height, 0f, 0f, 0f, 0f) >= height + 1f);
                    continue;
                }
                Assert.Equal(height, LiftedLand.Apply(x, z, height, 0f, 0f, 0f, 0f));
                // The land a block could stand on: the mountains and their foot are not it
                if (!RangeSites.IsNear(x, z, UplandsConfig.LiftedLandMaxRadius)) off++;
            }
            Assert.True(off > 0 && on > 0);
            // A regular sight, not a rarity: a fair share of the sampled land is lifted, beside the ranges that took some of it
            output.WriteLine($"lifted samples {on} of {on + off}");
            Assert.True(on * 200 > on + off, "more than one sample in two hundred lies on a lifted block");
        });
    }

    [Fact]
    public void ABlockRimIsASteepStepWithAThinSoilLipOverABareRockFace()
    {
        WithDynamicSeed(() =>
        {
            int rims = 0, steep = 0, lip = 0, faces = 0, bare = 0, printed = 0;
            for (var gx = -12; gx <= 12; gx++)
            for (var gz = -12; gz <= 12; gz++)
            {
                var site = LiftedLand.SiteAt(gx, gz);
                if (!site.Exists) continue;
                if (printed++ < 10)
                    output.WriteLine($"block ({site.X:F0}, {site.Z:F0}) r {site.Radius:F1} rise {site.Rise:F1} tier {site.TierRise:F1}");
                // Walk out from the center along +x past the rim (the last column on the top) and down the face to
                // the first column off the block
                var z = (int)MathF.Floor(site.Z);
                var x = (int)MathF.Floor(site.X);
                while (LiftedLand.LiftAt(x + 1, z, out var w) > 0f && w >= 0f) x++;
                var rimX = x;
                while (LiftedLand.LiftAt(x + 1, z, out var w) > 0f && w < 0f) x++;
                if (LiftedLand.LiftAt(x + 1, z, out _) > 0f) continue; // a notch in a jittered rim, not the foot
                var inside = Column(rimX, z);
                var foot = Column(x + 1, z);
                if (inside.Water >= inside.Height || foot.Water >= foot.Height) continue; // a river or lake cut it
                rims++;
                // The face runs out at most the band's width past the rim (plus the rim jitter) and drops at least a
                // block a block
                Assert.InRange(x - rimX, 0,
                    (int)MathF.Ceiling(UplandsConfig.LiftedLandWallMaxRun + UplandsConfig.LiftedLandRimJitter));
                if (inside.Height - foot.Height >= Math.Max(3, x - rimX)) steep++;
                if (inside.Dirt <= UplandsConfig.LiftedLandWallSoil) lip++;
                for (var fx = rimX + 1; fx <= x; fx++)
                {
                    var face = Column(fx, z);
                    if (face.Water >= face.Height) continue;
                    faces++;
                    if (face.Dirt == 0) bare++;
                }
            }
            output.WriteLine($"rims {rims}, steep {steep}, thin lip {lip}, face columns {faces}, bare {bare}");
            Assert.True(rims > 10);
            Assert.True(steep * 10 >= rims * 7, "most rims step up steeply");
            Assert.Equal(rims, lip);
            Assert.True(faces > 0, "some walls lean out over a face");
            Assert.Equal(faces, bare);
        });
    }

    [Fact]
    public void TheFaceFallsOffMonotonicallyFromTheRimToTheFootWithinItsRun()
    {
        for (var run = 0f; run <= UplandsConfig.LiftedLandWallMaxRun; run += 0.25f)
        {
            Assert.Equal(1f, LiftedLand.Batter(0f, run));
            var previous = 1f;
            for (var outside = 0.05f; outside <= UplandsConfig.LiftedLandWallMaxRun + 1f; outside += 0.05f)
            {
                var share = LiftedLand.Batter(outside, run);
                Assert.InRange(share, 0f, previous);
                if (outside >= run) Assert.Equal(0f, share);
                previous = share;
            }
        }
    }

    [Fact]
    public void AlongAHeadingTheFaceNeverRisesAndEndsWithinItsRun()
    {
        WithDynamicSeed(() =>
        {
            int headings = 0, sloped = 0;
            for (var gx = -8; gx <= 8; gx++)
            for (var gz = -8; gz <= 8; gz++)
            {
                var site = LiftedLand.SiteAt(gx, gz);
                if (!site.Exists || site.TierRise > 0f) continue;
                for (var k = 0; k < 24; k++)
                {
                    var angle = k * MathF.Tau / 24f;
                    var dx = MathF.Cos(angle);
                    var dz = MathF.Sin(angle);
                    var outline = site.Radius * site.Outline.Factor(dx, dz);
                    // From past every jittered rim column out beyond the widest run, a sample every quarter block
                    var previous = float.MaxValue;
                    var start = outline + UplandsConfig.LiftedLandRimJitter;
                    for (var d = start; d <= outline + UplandsConfig.LiftedLandWallMaxRun + 1f; d += 0.25f)
                    {
                        var lift = LiftedLand.LiftAt(site.X + dx * d, site.Z + dz * d, out var wall);
                        Assert.True(lift <= previous + 1e-4f, $"the face rises out from ({site.X:F0}, {site.Z:F0})");
                        if (lift > 0f) Assert.True(wall < 0f, "a column past the rim is on the face");
                        if (d >= outline + UplandsConfig.LiftedLandWallMaxRun) Assert.Equal(0f, lift);
                        if (d == start && lift > 0f) sloped++;
                        previous = lift;
                    }
                    headings++;
                }
            }
            output.WriteLine($"headings {headings}, still on the face past the rim jitter {sloped}");
            Assert.True(headings > 100);
            Assert.True(sloped * 5 >= headings, "a good share of the walls lean out past the rim");
        });
    }

    [Fact]
    public void TheWallRunStaysInItsBandAndVariesSmoothlyAlongTheRim()
    {
        WithDynamicSeed(() =>
        {
            int sites = 0, mixed = 0;
            float lowest = float.MaxValue, highest = 0f;
            for (var gx = -10; gx <= 10; gx++)
            for (var gz = -10; gz <= 10; gz++)
            {
                var site = LiftedLand.SiteAt(gx, gz);
                if (!site.Exists) continue;
                sites++;
                // Walk the outline a block at a time
                var circumference = MathF.Tau * site.Radius;
                var steps = (int)MathF.Ceiling(circumference);
                float siteLow = float.MaxValue, siteHigh = 0f, previous = -1f, px = 0f, pz = 0f;
                for (var k = 0; k <= steps; k++)
                {
                    var angle = k * MathF.Tau / steps;
                    var dx = MathF.Cos(angle);
                    var dz = MathF.Sin(angle);
                    var r = site.Radius * site.Outline.Factor(dx, dz);
                    var rx = site.X + dx * r;
                    var rz = site.Z + dz * r;
                    var run = LiftedLand.WallRun(rx, rz);
                    Assert.InRange(run, 0f, UplandsConfig.LiftedLandWallMaxRun);
                    // Smooth along the wall: per block walked it never jumps across most of the band
                    var step = MathF.Max(1f, MathF.Sqrt((rx - px) * (rx - px) + (rz - pz) * (rz - pz)));
                    if (previous >= 0f)
                        Assert.True(MathF.Abs(run - previous) <= 0.6f * UplandsConfig.LiftedLandWallMaxRun * step,
                            $"run jumps {previous:F2} -> {run:F2} along ({site.X:F0}, {site.Z:F0})");
                    px = rx;
                    pz = rz;
                    // A pure function of the point
                    Assert.Equal(run, LiftedLand.WallRun(site.X + dx * r, site.Z + dz * r));
                    previous = run;
                    siteLow = MathF.Min(siteLow, run);
                    siteHigh = MathF.Max(siteHigh, run);
                }
                lowest = MathF.Min(lowest, siteLow);
                highest = MathF.Max(highest, siteHigh);
                // Both a near-sheer stretch and a wide-spreading one on the same wall
                if (siteLow < 0.5f && siteHigh > 0.5f * UplandsConfig.LiftedLandWallMaxRun) mixed++;
            }
            output.WriteLine($"sites {sites}, mixed walls {mixed}, run {lowest:F2}..{highest:F2}");
            Assert.True(sites > 20);
            Assert.True(mixed * 2 >= sites, "most walls mix sheer and spreading stretches");
            Assert.True(lowest < 0.1f && highest > 0.9f * UplandsConfig.LiftedLandWallMaxRun, "the run spans its band");
        });
    }

    [Fact]
    public void NoBlockStandsOnOrAgainstARockTower()
    {
        WithDynamicSeed(() =>
        {
            int blocks = 0, refused = 0;
            for (var gx = -30; gx <= 30; gx++)
            for (var gz = -30; gz <= 30; gz++)
            {
                var site = LiftedLand.SiteAt(gx, gz);
                if (!site.Exists) continue;
                blocks++;
                // The whole footprint (its reach) plus the gap stays off every tower outline
                Assert.False(RockTowers.IsNear(site.X, site.Z, site.Reach + UplandsConfig.LiftedLandGap),
                    $"block ({site.X:F0}, {site.Z:F0}) stands by a rock tower");
            }
            // The gate bites: some cell centers inside the searched area do lie by a tower
            for (var x = -3600; x <= 3600; x += 120)
            for (var z = -3600; z <= 3600; z += 120)
                if (RockTowers.IsNear(x, z, 40f)) refused++;
            output.WriteLine($"blocks {blocks}, tower-near probes {refused}");
            Assert.True(blocks > 0 && refused > 0);
        });
    }

    [Fact]
    public void AboutHalfTheBlocksTiltSteeplyWithinTheBandWhileTheRestStayNearlyFlat()
    {
        WithDynamicSeed(() =>
        {
            int sloped = 0, flat = 0;
            for (var gx = -20; gx <= 20; gx++)
            for (var gz = -20; gz <= 20; gz++)
            {
                var site = LiftedLand.SiteAt(gx, gz);
                if (!site.Exists) continue;
                var tilt = MathF.Sqrt(site.TiltX * site.TiltX + site.TiltZ * site.TiltZ);
                // A flat block keeps at most a barely-there tilt; anything past that is a sloped block
                if (tilt <= 0.5f * UplandsConfig.LiftedLandMaxTilt) { flat++; continue; }
                sloped++;
                if (site.TierRise > 0f) continue;
                // Two points inside the block, across its center along the tilt: the drop between them over their distance
                var ux = site.TiltX / tilt;
                var uz = site.TiltZ / tilt;
                var r = 0.4f * site.Radius;
                var high = LiftedLand.LiftAt(site.X + ux * r, site.Z + uz * r, out _);
                var low = LiftedLand.LiftAt(site.X - ux * r, site.Z - uz * r, out _);
                var grade = (high - low) / (2f * r);
                // Steep, inside the band (a wide block's lean capped), and the low side still stands a wall's height up
                var minGrade = MathF.Min(UplandsConfig.LiftedLandMinSlope, UplandsConfig.LiftedLandMaxSlopeTilt / site.Radius);
                Assert.InRange(grade, minGrade - 1e-3f, UplandsConfig.LiftedLandMaxSlope + 1e-3f);
                Assert.True(tilt <= UplandsConfig.LiftedLandMaxSlopeTilt + 1e-3f);
                Assert.True(site.Rise - tilt * (1f + UplandsConfig.LiftedLandLobing) >= UplandsConfig.LiftedLandMinRise - 1e-3f,
                    $"block ({site.X:F0}, {site.Z:F0}) low side sinks under a wall's height");
                if (sloped <= 8)
                    output.WriteLine($"sloped block ({site.X:F0}, {site.Z:F0}) r {site.Radius:F1} grade {grade:F2} drop {high - low:F1} toward ({-ux:F2}, {-uz:F2})");
            }
            output.WriteLine($"sloped {sloped}, nearly flat {flat}");
            // A good share of each, not a rarity of either
            var total = sloped + flat;
            Assert.True(total > 40);
            Assert.True(sloped * 4 >= total && flat * 4 >= total, "both sloped and flat blocks are common");
        });
    }

    [Fact]
    public void TheVerdictIsAPureFunctionOfCellAndSeed()
    {
        WithDynamicSeed(() =>
        {
            var first = new LiftedLandSite[11 * 11];
            for (var i = 0; i < first.Length; i++) first[i] = LiftedLand.SiteAt(i % 11 - 5, i / 11 - 5);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = first.Length - 1; i >= 0; i--)
            {
                var again = LiftedLand.SiteAt(i % 11 - 5, i / 11 - 5);
                Assert.Equal(first[i].Exists, again.Exists);
                Assert.Equal(first[i].Rise, again.Rise);
                Assert.Equal(first[i].TiltX, again.TiltX);
                Assert.Equal(first[i].TiltZ, again.TiltZ);
            }
        });
    }
}
