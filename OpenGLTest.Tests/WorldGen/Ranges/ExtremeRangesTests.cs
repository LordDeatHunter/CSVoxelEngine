using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>
/// The extreme ranges' rules (<see cref="ExtremeRanges"/>): absent on Legacy worlds, in the spawn clearing and past
/// the coast; never lowering land nor passing the summit or the terrain ceiling; rare but present; rising steeply out
/// of low land; bare rock without funky terrain on their bodies; a pure function of position and seed; and no water
/// left hanging over their slopes.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ExtremeRangesTests
{
    private const int SweepHalfExtent = 9000;
    private const int SweepStride = 64;

    private static float ProfileAt(float x, float z) =>
        ExtremeRanges.Profile(x, z, BiomeClassifier.PreIslandOceanWeight(x, z));

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    /// <summary>Sweep points whose profile is at least <paramref name="min"/>, nearest the origin first.</summary>
    private static List<(int X, int Z)> RangePoints(float min)
    {
        var points = new List<(int X, int Z)>();
        for (var x = -SweepHalfExtent; x <= SweepHalfExtent; x += SweepStride)
        for (var z = -SweepHalfExtent; z <= SweepHalfExtent; z += SweepStride)
            if (ProfileAt(x, z) >= min) points.Add((x, z));
        points.Sort((a, b) => ((long)a.X * a.X + (long)a.Z * a.Z).CompareTo((long)b.X * b.X + (long)b.Z * b.Z));
        return points;
    }

    [Fact]
    public void ThereIsNoRangeOnLegacyInTheSpawnClearingOrPastTheCoast()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            for (var x = -SweepHalfExtent; x <= SweepHalfExtent; x += 4 * SweepStride)
            for (var z = -SweepHalfExtent; z <= SweepHalfExtent; z += 4 * SweepStride)
                Assert.Equal(0f, ProfileAt(x, z));

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var x = -SweepHalfExtent; x <= SweepHalfExtent; x += SweepStride)
            for (var z = -SweepHalfExtent; z <= SweepHalfExtent; z += SweepStride)
            {
                var pre = BiomeClassifier.PreIslandOceanWeight(x, z);
                if (TerrainRelief.SpawnClear(x, z) > 0f && pre < WorldGenerationConfig.OceanShoreWeight) continue;
                Assert.Equal(0f, ExtremeRanges.Profile(x, z, pre));
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        }
    }

    [Fact]
    public void ApplyIsTheIdentityOffARangeAndClimbsBetweenTheLandAndTheSummit()
    {
        WithDynamic(() =>
        {
            var random = new Random(7);
            for (var i = 0; i < 20000; i++)
            {
                var x = random.Next(-20000, 20000);
                var z = random.Next(-20000, 20000);
                var land = -20f + 200f * random.NextSingle();
                var summit = 60f + 130f * random.NextSingle();
                var profile = random.Next(4) == 0 ? 0f : random.NextSingle();

                var height = ExtremeRanges.Apply(x, z, land, profile, summit);

                if (profile <= 0f || summit <= land)
                {
                    Assert.Equal(BitConverter.SingleToInt32Bits(land), BitConverter.SingleToInt32Bits(height));
                    continue;
                }
                Assert.InRange(height, land, summit);
            }
        });
    }

    [Fact]
    public void EverySummitStaysUnderTheTerrainCeiling()
    {
        WithDynamic(() =>
        {
            foreach (var (x, z) in RangePoints(0.01f))
            for (var arid = 0f; arid <= 1f; arid += 0.25f)
                Assert.True(ExtremeRanges.SummitAt(x, z, arid) < WorldGenerationConfig.DynamicReliefCeilingHeight);
        });
    }

    [Fact]
    public void RangesAreRareButPresent()
    {
        WithDynamic(() =>
        {
            int land = 0, ranged = 0;
            for (var x = -SweepHalfExtent; x <= SweepHalfExtent; x += SweepStride)
            for (var z = -SweepHalfExtent; z <= SweepHalfExtent; z += SweepStride)
            {
                var pre = BiomeClassifier.PreIslandOceanWeight(x, z);
                if (pre >= WorldGenerationConfig.OceanShoreWeight) continue;
                land++;
                if (ExtremeRanges.IsBare(ExtremeRanges.Profile(x, z, pre))) ranged++;
            }
            Assert.True(ranged > 0, "no range in the sweep");
            // Rare: most land keeps its old mountains and plains
            Assert.True(ranged < land / 10, $"{ranged} of {land} land samples carry a range");
        });
    }

    [Fact]
    public void ARangeRisesSteeplyOutOfLowLand()
    {
        WithDynamic(() =>
        {
            const int reach = 48;
            const float lowLand = 30f;
            const float minClimb = 60f;
            foreach (var (x, z) in RangePoints(0.5f))
            {
                for (var dx = -reach; dx <= reach; dx += 4)
                for (var dz = -reach; dz <= reach; dz += 4)
                {
                    var top = TerrainGenerator.LandHeight(x + dx, z + dz, out _, out _, out _, out _);
                    if (top < lowLand + minClimb) continue;
                    // A foot within `reach` of that top, on low land
                    for (var a = 0; a < 16; a++)
                    {
                        var fx = x + dx + reach * MathF.Cos(a * MathF.Tau / 16f);
                        var fz = z + dz + reach * MathF.Sin(a * MathF.Tau / 16f);
                        var foot = TerrainGenerator.LandHeight(fx, fz, out _, out var oceanWeight, out _, out _);
                        if (oceanWeight <= 0f && foot <= lowLand && top - foot >= minClimb) return;
                    }
                }
            }
            Assert.Fail("no range climbs steeply out of low land in the sweep");
        });
    }

    [Fact]
    public void TheRangeBodyIsBareRockWithoutFunkUnderTheCeilingAndHoldsNoHangingWater()
    {
        WithDynamic(() =>
        {
            var points = RangePoints(0.5f);
            Assert.NotEmpty(points);
            var checkedBare = 0;
            foreach (var (px, pz) in points.GetRange(0, Math.Min(6, points.Count)))
            {
                var cx = px >> Chunk.SizeShift;
                var cz = pz >> Chunk.SizeShift;
                for (var ox = -2; ox <= 2; ox++)
                for (var oz = -2; oz <= 2; oz++)
                {
                    var column = TerrainGenerator.Compute(cx + ox, cz + oz);
                    for (var x = 0; x < Chunk.Size; x++)
                    for (var z = 0; z < Chunk.Size; z++)
                    {
                        var i = (x << Chunk.SizeShift) | z;
                        var wx = ((cx + ox) << Chunk.SizeShift) + x;
                        var wz = ((cz + oz) << Chunk.SizeShift) + z;
                        Assert.True(column.Heights[i] <= WorldGenerationConfig.DynamicReliefCeilingHeight);
                        AssertWaterRests(column, x, z);
                        var profile = ProfileAt(wx, wz);
                        if (!ExtremeRanges.IsBare(profile)) continue;
                        Assert.Equal(0f, ExtremeRanges.FunkShare(wx, wz));
                        // A wet column and an oasis disc keep their own cover
                        if (column.Heights[i] < column.WaterLevel[i] || column.Oasis[i]) continue;
                        Assert.True(column.DirtDepth[i] == 0, $"soil {column.DirtDepth[i]} at ({wx}, {wz}) h={column.Heights[i]} w={column.WaterLevel[i]} p={profile} {column.Biomes[i]}");
                        checkedBare++;
                    }
                }
            }
            Assert.True(checkedBare > 0);
        });
    }

    /// <summary>A wet column's water is held by every in-chunk neighbor: one standing lower than the water and dry
    /// (holding no water that high) would leave it hanging.</summary>
    private static void AssertWaterRests(ColumnData column, int x, int z)
    {
        var i = (x << Chunk.SizeShift) | z;
        var level = column.WaterLevel[i];
        if (level == TerrainGenerator.NoWater || column.Heights[i] >= level) return;
        foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
        {
            if ((nx | nz) is < 0 or >= Chunk.Size) continue;
            var j = (nx << Chunk.SizeShift) | nz;
            var held = column.Heights[j] >= level - 1 || column.WaterLevel[j] != TerrainGenerator.NoWater
                && column.WaterLevel[j] >= level - 1;
            Assert.True(held, $"water at level {level} hangs beside a dry column {column.Heights[j]} ({nx}, {nz})");
        }
    }

    [Fact]
    public void TheProfileIsAPureFunctionOfPositionAndSeed()
    {
        WithDynamic(() =>
        {
            var points = RangePoints(0.2f).GetRange(0, 50);
            var first = points.ConvertAll(p => ProfileAt(p.X, p.Z));
            WorldSeed.Apply(WorldSeed.Default + 1, WorldGenProfile.Dynamic);
            var other = points.ConvertAll(p => ProfileAt(p.X, p.Z));
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var again = points.ConvertAll(p => ProfileAt(p.X, p.Z));

            Assert.Equal(first, again);
            Assert.NotEqual(first, other);
        });
    }
}
