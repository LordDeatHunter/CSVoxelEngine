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
    public void RockColumnPreflightsEveryCellAndResetsWrittenState()
    {
        const ushort floor = 11, water = 22, rock = 33, lava = 44, ore = 55;
        const int x = 4, z = 6, floorY = -20, chunkY0 = -32;
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var state = new byte[blocks.Length];
        var host = Chunk.Idx(x, floorY - chunkY0, z);
        var first = Chunk.Idx(x, floorY - chunkY0 + 1, z);
        var second = Chunk.Idx(x, floorY - chunkY0 + 2, z);
        void Prepare()
        {
            blocks[host] = floor;
            blocks[first] = water;
            blocks[second] = water;
            state[first] = 0;
            state[second] = 0;
        }
        bool Write() => OceanRockFields.TryWriteColumn(blocks, state, x, z,
            floorY, chunkY0, 2, floor, water, rock);

        Prepare();
        blocks[second] = lava;
        Assert.False(Write());
        Assert.Equal(water, blocks[first]);
        Prepare();
        blocks[second] = 0;
        Assert.False(Write());
        Assert.Equal(water, blocks[first]);
        Prepare();
        blocks[second] = ore;
        Assert.False(Write());
        Assert.Equal(water, blocks[first]);
        Prepare();
        blocks[host] = ore;
        Assert.False(Write());
        Assert.Equal(water, blocks[first]);
        Prepare();
        state[second] = 1;
        Assert.False(Write());
        Assert.Equal(water, blocks[first]);
        Prepare();
        Assert.False(OceanRockFields.TryWriteColumn(blocks, state, x, z,
            chunkY0 - 1, chunkY0, 2, floor, water, rock));
        Assert.Equal(water, blocks[first]);
        Prepare();
        Assert.True(Write());
        Assert.Equal(rock, blocks[first]);
        Assert.Equal(rock, blocks[second]);
        Assert.Equal(0, state[first]);
        Assert.Equal(0, state[second]);
    }
}
