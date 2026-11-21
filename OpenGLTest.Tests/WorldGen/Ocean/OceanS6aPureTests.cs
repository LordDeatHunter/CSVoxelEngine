using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Ocean;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>Small explicit-input controls; these facts do not initialize world generation.</summary>
public sealed class OceanS6aPureTests
{
    [Fact]
    public void FieldHasSharedCornersAndZeroMask()
    {
        var left = new OceanHabitatField(0.2f, 0.8f, 0.4f, 0.6f);
        var right = new OceanHabitatField(0.8f, 0.3f, 0.6f, 0.1f);
        Assert.Equal(left.Sample(Chunk.Size, 0f), right.Sample(0f, 0f));
        Assert.Equal(left.Sample(Chunk.Size, Chunk.Size), right.Sample(0f, Chunk.Size));
        Assert.InRange(left.Sample(8f, 8f), 0.2f, 0.8f);
        Assert.Equal(OceanHabitat.None, left.Classify(false, true, 0, -20, 8f, 8f));
        Assert.Equal(OceanHabitat.None, left.Classify(true, false, 0, -20, 8f, 8f));
        Assert.Equal(OceanHabitat.None, left.Classify(true, true, -1, -20, 8f, 8f));
        Assert.Equal(OceanHabitat.None, left.Classify(true, true, 0, -2, 8f, 8f));
    }

    [Fact]
    public void ReliefAdmissionIsZeroAtEveryEdgeAndGrowsInward()
    {
        const float floor = -60f;
        var sea = WorldGenerationConfig.SeaLevel;
        float minDepthFloor = sea - WorldFeatureConfig.OceanReliefMinDepth;

        Assert.Equal(0f, OceanRelief.Admission(false, true, sea, 0.8f, floor));
        Assert.Equal(0f, OceanRelief.Admission(true, false, sea, 0.8f, floor));
        Assert.Equal(0f, OceanRelief.Admission(true, true, sea - 1, 0.8f, floor));
        Assert.Equal(0f, OceanRelief.Admission(true, true, sea, 0.5f, floor));
        Assert.Equal(0f, OceanRelief.Admission(true, true, sea, 0.8f, minDepthFloor));

        var nearWeightEdge = OceanRelief.Admission(true, true, sea, 0.5001f, floor);
        var nearDepthEdge = OceanRelief.Admission(true, true, sea, 0.8f, minDepthFloor - 0.01f);
        var full = OceanRelief.Admission(true, true, sea, 0.8f, floor);
        Assert.InRange(nearWeightEdge, 0f, 0.01f);
        Assert.InRange(nearDepthEdge, 0f, 0.01f);
        Assert.True(full > nearWeightEdge && full > nearDepthEdge && full <= 1f);
    }

    [Fact]
    public void ReliefBlendNeverLowersAndStaysSubmerged()
    {
        const float floor = -60f;
        var cap = WorldGenerationConfig.SeaLevel - WorldFeatureConfig.OceanReliefTopClearance;

        Assert.Equal(floor, OceanRelief.Blend(floor, -10f, 0f));
        Assert.Equal(floor, OceanRelief.Blend(floor, floor - 20f, 1f));
        Assert.Equal(cap, OceanRelief.Blend(floor, cap + 50f, 1f));
        var half = OceanRelief.Blend(floor, -20f, 0.5f);
        Assert.True(half > floor && half < OceanRelief.Blend(floor, -20f, 1f));
    }

    [Theory]
    [InlineData((byte)OceanSeamountKind.Peak)]
    [InlineData((byte)OceanSeamountKind.Guyot)]
    [InlineData((byte)OceanSeamountKind.Terraced)]
    public void SeamountLiftsOnlyInsideItsOutlineAndNeverLowers(byte kind)
    {
        const float floor = -60f;
        const int peak = -40;
        const float radius = 30f;
        var site = new OceanSeamount(0, 0, peak, radius, 0.6f, 1.5f, 1.2f, (OceanSeamountKind)kind);

        // Outside the roughened outline, in every direction and at either detail extreme
        var outside = radius * (1f + WorldFeatureConfig.OceanSeamountRoughness) + 0.5f;
        foreach (var detail in new[] { -1f, 0f, 1f })
        foreach (var (dx, dz) in new[] { (outside, 0f), (0f, outside), (-outside, 0f), (0f, -outside) })
            Assert.Equal(floor, site.Raise(floor, site.ShapeAt(dx, dz, detail)));

        // The summit reaches the peak (a stepped mount to within its last bench); the flank sits
        // between the floor and the summit
        var summit = site.Raise(floor, site.ShapeAt(0f, 0f, 0f));
        Assert.InRange(summit, peak - WorldFeatureConfig.OceanSeamountTerraceStep, peak + 0.001f);
        for (var step = 1; step < 30; step++)
        {
            var raised = site.Raise(floor, site.ShapeAt(step, 0f, 0f));
            Assert.InRange(raised, floor, summit + WorldFeatureConfig.OceanSeamountTerraceStep);
        }

        // A narrow site never becomes a spire: its summit rises no more than its radius allows
        var narrow = new OceanSeamount(0, 0, -6, 10f, 0f, 1f, 1f, OceanSeamountKind.Peak);
        Assert.True(narrow.Raise(floor, 1f) - floor <= 10f * WorldFeatureConfig.OceanSeamountMaxAspect);

        // A floor already above the peak is left alone
        Assert.Equal(peak + 5f, site.Raise(peak + 5f, 1f));
    }

    [Fact]
    public void SeamountOutlineIsNotACircle()
    {
        var site = new OceanSeamount(0, 0, -10, 30f, 0f, 1.8f, 1f, OceanSeamountKind.Peak);

        // The same distance along and across the heading gives different lifts, and the detail
        // noise moves the outline: neither a radial cone nor a fixed footprint
        Assert.True(site.ShapeAt(15f, 0f, 0f) > site.ShapeAt(0f, 15f, 0f));
        Assert.True(site.ShapeAt(15f, 0f, -1f) > site.ShapeAt(15f, 0f, 1f));
    }

    [Fact]
    public void FormationRockNeedsStrengthAndStaysInsideItsColumnsReach()
    {
        const float solid = 1f;   // a shelf sample no threshold refuses
        var reach = (int)WorldFeatureConfig.OceanFormationReach;

        Assert.False(OceanFormations.IsRock(solid, 0f, 0f, 1, 0f, 1f));
        Assert.False(OceanFormations.IsRock(solid, 0f, 0f, 0, 1f, 1f));
        Assert.True(OceanFormations.IsRock(solid, 0f, 0f, 1, 1f, 0f));
        Assert.False(OceanFormations.IsRock(solid, 0f, 0f, reach, 1f, 1f));
        // A weaker column reaches less high
        Assert.True(OceanFormations.IsRock(solid, 0f, 0f, reach / 2 + 1, 1f, 0f));
        Assert.False(OceanFormations.IsRock(solid, 0f, 0f, reach / 2 + 1, 0.5f, 0f));
    }

    [Fact]
    public void AShelfNeedsMoreNoiseTheHigherItStands()
    {
        // The lowest shelf sample that is rock never falls with the height over the floor: rock high
        // up has rock under it at the same sample, so shelves hang off the floor instead of floating
        var previous = float.NegativeInfinity;
        for (var above = 1; above < (int)WorldFeatureConfig.OceanFormationReach; above++)
        {
            var lowest = float.PositiveInfinity;
            for (var sample = -1f; sample <= 1f; sample += 0.01f)
            {
                if (!OceanFormations.IsRock(sample, 1f, 1f, above, 1f, 0f)) continue;
                lowest = sample;
                break;
            }
            Assert.True(lowest >= previous, $"the shelf threshold fell at {above} blocks over the floor");
            previous = lowest;
        }
    }

    [Fact]
    public void AnArchIsATubeAroundTheCommonZeroOnlyWhereItsRegionCarriesArches()
    {
        const float open = -1f;   // a shelf sample no threshold admits
        Assert.True(OceanFormations.IsRock(open, 0f, 0f, 4, 1f, 1f));
        Assert.False(OceanFormations.IsRock(open, 0f, 0f, 4, 1f, 0f));
        Assert.False(OceanFormations.IsRock(open, 0.5f, 0f, 4, 1f, 1f));
        Assert.False(OceanFormations.IsRock(open, 0f, 0.5f, 4, 1f, 1f));
    }

    [Fact]
    public void FormationStrengthIsZeroOffTheDeepSea()
    {
        var sea = WorldGenerationConfig.SeaLevel;
        for (var x = -2000; x <= 2000; x += 250)
        {
            Assert.Equal(0f, OceanFormations.ColumnStrength(x, 77, false, sea, -60, out _));
            Assert.Equal(0f, OceanFormations.ColumnStrength(x, 77, true, sea + 1, -60, out _));
            Assert.Equal(0f, OceanFormations.ColumnStrength(x, 77, true, sea,
                sea - WorldFeatureConfig.OceanFormationMinDepth, out _));
            Assert.InRange(OceanFormations.ColumnStrength(x, 77, true, sea, -60, out var arch), 0f, 1f);
            Assert.InRange(arch, 0f, 1f);
        }
    }
}
