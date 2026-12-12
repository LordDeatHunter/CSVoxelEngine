using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Uplands;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Uplands;

/// <summary>
/// Double hills, stacked hills (<see cref="DoubleHills"/>): most temperate hill country wears a broad base swell
/// with smaller hills riding on it and humps riding on those, each tier only on higher ground, valleys left open,
/// slopes walkable, and every column outside the temperate mask keeps its height exactly.
/// </summary>
[Collection("Worldgen seed")]
public sealed class DoubleHillTests
{
    private static readonly DoubleHillClimate Temperate = new(0f, 0f, 0f, 0f, 0f, 0f);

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

    [Fact]
    public void TheTermIsExactlyZeroOutsideItsTemperateMask()
    {
        WithDynamicSeed(() =>
        {
            var excluded = new[]
            {
                Temperate with { Ocean = 1f }, Temperate with { Desert = 1f }, Temperate with { Jungle = 1f },
                Temperate with { Highland = 1f }, Temperate with { Wetland = 1f },
            };
            var unmasked = 0;
            for (var x = -4000; x <= 4000; x += 53)
            for (var z = -4000; z <= 4000; z += 59)
            {
                // Sea, desert, jungle, highland or wetland ground wears none, whatever the mask says
                foreach (var climate in excluded) Assert.Equal(0f, DoubleHills.HeightDelta(x, z, 1f, climate));
                if (DoubleHills.Weight(x, z, Temperate) > 0f) continue;
                unmasked++;
                Assert.Equal(0f, DoubleHills.HeightDelta(x, z, 0.9f, Temperate));
            }
            Assert.True(unmasked > 0, "some temperate regions stay plain");
        });
    }

    [Fact]
    public void MostTemperateHillCountryWearsStackedHills()
    {
        WithDynamicSeed(() =>
        {
            int temperate = 0, worn = 0;
            for (var x = -6000; x <= 6000; x += 97)
            for (var z = -6000; z <= 6000; z += 89)
            {
                TerrainGenerator.LandHeight(x, z, out var biome, out _, out _, out _);
                if (biome is not (Biome.Forest or Biome.Taiga or Biome.Steppe or Biome.Savanna)) continue;
                temperate++;
                if (DoubleHills.Weight(x, z, Temperate) > 0f) worn++;
            }
            Assert.True(temperate > 0);
            Assert.True(worn * 2 > temperate, $"{worn} of {temperate} temperate columns wear stacked hills");
            Assert.True(worn < temperate, "some temperate regions stay plain");
        });
    }

    [Fact]
    public void EachTierRidesOnlyOnTheTierBelow()
    {
        WithDynamicSeed(() =>
        {
            var fullStacks = 0;
            for (var x = -4000; x <= 4000; x += 23)
            for (var z = -4000; z <= 4000; z += 29)
            foreach (var mainHill in new[] { 0f, 0.5f, 1f })
            {
                var tiers = DoubleHills.Tiers(x, z, mainHill);
                if (tiers.Back > 0f)
                    Assert.True(MathF.Max(tiers.Base, mainHill) > UplandsConfig.DoubleHillRideStart,
                        $"a back hill at ({x}, {z}) stands on low ground");
                if (tiers.Hump > 0f)
                    Assert.True(tiers.Back > UplandsConfig.DoubleHillRideStart, $"a hump at ({x}, {z}) stands off a hill");
                if (tiers.Hump > 0f) fullStacks++;
            }
            Assert.True(fullStacks > 0, "some hills carry all three tiers");
        });
    }

    [Fact]
    public void ValleysBetweenBasesStayOpen()
    {
        WithDynamicSeed(() =>
        {
            int valleys = 0, raised = 0;
            for (var x = -4000; x <= 4000; x += 31)
            for (var z = -4000; z <= 4000; z += 37)
            {
                if (DoubleHills.Weight(x, z, Temperate) <= 0f) continue;
                var delta = DoubleHills.HeightDelta(x, z, 0f, Temperate);
                // The term only ever raises land
                Assert.True(delta >= 0f);
                if (DoubleHills.Tiers(x, z, 0f).Base > 0f)
                {
                    raised++;
                    continue;
                }
                // Off every base and off every ordinary hill the valley floor gains nothing
                valleys++;
                Assert.Equal(0f, delta);
            }
            Assert.True(valleys > 0, "open valleys run between the bases");
            Assert.True(raised > 0, "bases rise inside the mask");
        });
    }

    [Fact]
    public void SlopesStayWalkableAcrossEveryColumnAndChunkBorder()
    {
        WithDynamicSeed(() =>
        {
            // Neighboring columns (chunk borders included: the term is a function of world position only) differ by
            // at most one block, so the term's slopes break into single grassy steps and never into a cliff
            for (var x = -3000; x <= 3000; x += 41)
            for (var z = -3000; z <= 3000; z += 43)
            foreach (var mainHill in new[] { 0f, 0.6f })
            {
                var here = DoubleHills.HeightDelta(x, z, mainHill, Temperate);
                Assert.True(MathF.Abs(DoubleHills.HeightDelta(x + 1, z, mainHill, Temperate) - here) <= 1f);
                Assert.True(MathF.Abs(DoubleHills.HeightDelta(x, z + 1, mainHill, Temperate) - here) <= 1f);
            }
        });
    }

    [Fact]
    public void TheTermIsAPureFunctionOfPositionAndSeed()
    {
        WithDynamicSeed(() =>
        {
            var before = new float[40];
            for (var i = 0; i < before.Length; i++) before[i] = DoubleHills.HeightDelta(i * 173f, i * -211f, 0.4f, Temperate);
            WorldSeed.Apply(WorldSeed.Default + 1, WorldGenProfile.Dynamic);
            var other = 0;
            for (var i = 0; i < before.Length; i++)
                if (DoubleHills.HeightDelta(i * 173f, i * -211f, 0.4f, Temperate) != before[i]) other++;
            Assert.True(other > 0, "another seed lays other hills");
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = 0; i < before.Length; i++)
                Assert.Equal(before[i], DoubleHills.HeightDelta(i * 173f, i * -211f, 0.4f, Temperate));
        });
    }
}
