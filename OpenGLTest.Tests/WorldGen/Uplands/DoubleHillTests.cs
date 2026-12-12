using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Uplands;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Uplands;

/// <summary>
/// Double hills (<see cref="DoubleHills"/>): a second, smaller hill rides only on the back of an existing one, only in
/// temperate regions its mask picks, and leaves every other column's height exactly as it was.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DoubleHillTests
{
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
            var masked = 0;
            for (var x = -4000; x <= 4000; x += 53)
            for (var z = -4000; z <= 4000; z += 59)
            {
                // Arid, jungle or highland land wears none, whatever the mask says
                Assert.Equal(0f, DoubleHills.HeightDelta(x, z, 1f, 1f, 1f, 1f, 0f, 0f));
                Assert.Equal(0f, DoubleHills.HeightDelta(x, z, 1f, 1f, 1f, 0f, 1f, 0f));
                Assert.Equal(0f, DoubleHills.HeightDelta(x, z, 1f, 1f, 1f, 0f, 0f, 1f));
                if (DoubleHills.Weight(x, z, 0f, 0f, 0f) > 0f) continue;
                masked++;
                Assert.Equal(0f, DoubleHills.HeightDelta(x, z, 0.9f, 1f, 1f, 0f, 0f, 0f));
            }
            Assert.True(masked > 0, "most land wears no double hills");
        });
    }

    [Fact]
    public void TheBackHillRisesOnlyWhereAHillAlreadyStands()
    {
        WithDynamicSeed(() =>
        {
            var raised = 0;
            for (var x = -4000; x <= 4000; x += 23)
            for (var z = -4000; z <= 4000; z += 29)
            {
                if (DoubleHills.Weight(x, z, 0f, 0f, 0f) <= 0f) continue;
                // A flat valley floor (no main hill) gains nothing
                Assert.Equal(0f, DoubleHills.HeightDelta(x, z, 0f, 1f, 1f, 0f, 0f, 0f));
                // A hilltop gains at most the back hill, and the stack never outgrows main hill plus back hill
                var delta = DoubleHills.HeightDelta(x, z, 1f, 1f, 1f, 0f, 0f, 0f);
                Assert.True(delta <= UplandsConfig.DoubleHillBackAmplitude);
                if (delta > 0f) raised++;
            }
            Assert.True(raised > 0, "some hilltops carry a back hill");
        });
    }
}
