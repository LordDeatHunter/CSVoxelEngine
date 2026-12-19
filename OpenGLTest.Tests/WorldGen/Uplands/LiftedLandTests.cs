using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Uplands;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Uplands;

/// <summary>
/// Lifted land (<see cref="LiftedLand"/>): the term is the exact identity off every block and wherever its fade is 0,
/// the blocks are a regular sight on grass land, about half tilt steeply within the configured band, their rims stand as sheer steps over the land round them, and a rim
/// column keeps only a thin lip of soil so its wall shows rock.
/// </summary>
[Collection("Worldgen seed")]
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
                off++;
                Assert.Equal(height, LiftedLand.Apply(x, z, height, 0f, 0f, 0f, 0f));
            }
            Assert.True(off > 0 && on > 0);
            // A regular sight, not a rarity: a fair share of the sampled land is lifted
            output.WriteLine($"lifted samples {on} of {on + off}");
            Assert.True(on * 100 > (on + off), "more than one sample in a hundred lies on a lifted block");
        });
    }

    [Fact]
    public void ABlockRimIsASheerStepWithAThinSoilLip()
    {
        WithDynamicSeed(() =>
        {
            int rims = 0, sheer = 0, lip = 0, printed = 0;
            for (var gx = -12; gx <= 12; gx++)
            for (var gz = -12; gz <= 12; gz++)
            {
                var site = LiftedLand.SiteAt(gx, gz);
                if (!site.Exists) continue;
                if (printed++ < 10)
                    output.WriteLine($"block ({site.X:F0}, {site.Z:F0}) r {site.Radius:F1} rise {site.Rise:F1} tier {site.TierRise:F1}");
                // Walk out from the center along +x to the first column off the block
                var z = (int)MathF.Floor(site.Z);
                var x = (int)MathF.Floor(site.X);
                while (LiftedLand.LiftAt(x + 1, z, out _) > 0f) x++;
                var inside = Column(x, z);
                var outside = Column(x + 1, z);
                if (inside.Water >= inside.Height || outside.Water >= outside.Height) continue; // a river or lake cut it
                rims++;
                if (inside.Height - outside.Height >= 3) sheer++;
                if (inside.Dirt <= UplandsConfig.LiftedLandWallSoil) lip++;
            }
            output.WriteLine($"rims {rims}, sheer {sheer}, thin lip {lip}");
            Assert.True(rims > 10);
            Assert.True(sheer * 10 >= rims * 7, "most rims step up sheer");
            Assert.Equal(rims, lip);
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
