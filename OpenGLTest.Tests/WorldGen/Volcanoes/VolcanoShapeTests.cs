using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>Pure caldera geometry and classification rules; these controls need no world scan.</summary>
public sealed class VolcanoShapeTests
{
    private static readonly VolcanoSite Site = new(true, 0f, 0f, 100f, 40f, 120, 100f);

    [Fact]
    public void OceanAndOldDesertWinTheSyntheticProvince()
    {
        const float province = 1f;
        Assert.Equal(Biome.Ocean, BiomeClassifier.Classify(1f, 0f, 1f, 1f, 1f, 0f, province));
        Assert.Equal(Biome.Desert, BiomeClassifier.Classify(0f, 0f, 1f, 1f, 1f, 0f, province));
        Assert.Equal(Biome.Charred, BiomeClassifier.Classify(0f, 0f, 1f, 0f, 0f, 1f, province));
        Assert.Equal(Biome.Forest, BiomeClassifier.Classify(0f, 0f, 0f, 0f, 0f));
    }

    [Fact]
    public void ConeHasExactOutsideIdentityAndAnAssignedCraterFunnel()
    {
        const float oldHeight = 73.125f;
        Assert.Equal(oldHeight, VolcanoShape.HeightAt(default, 0f, 0f, oldHeight));
        Assert.Equal(oldHeight, VolcanoShape.HeightAt(Site, Site.Radius, 0f, oldHeight));
        Assert.Equal(oldHeight, VolcanoShape.HeightAt(Site, Site.Radius + 1f, 0f, oldHeight));
        Assert.Equal(Site.Floor, VolcanoShape.HeightAt(Site, Site.CraterRadius - 0.1f, 0f, oldHeight));
        Assert.False(VolcanoShape.InCrater(Site, Site.CraterRadius, 0f));
        Assert.True(VolcanoShape.InGuard(Site, Site.CraterRadius, 0f));
        Assert.False(VolcanoShape.InGuard(Site,
            Site.CraterRadius + WorldGenerationConfig.VolcanoGuard, 0f));
        var shoulder = VolcanoShape.HeightAt(Site, Site.CraterRadius +
            WorldGenerationConfig.VolcanoWallWidth, 0f, oldHeight);
        Assert.True(shoulder > Site.Floor);
        Assert.True(shoulder <= WorldGenerationConfig.DynamicReliefCeilingHeight);
    }

    [Fact]
    public void CraterWallAndOuterDiscJoinWithoutAStep()
    {
        const float oldHeight = 73.125f;
        const float delta = 0.001f;
        var boundaries = new[] { Site.CraterRadius,
            Site.CraterRadius + WorldGenerationConfig.VolcanoWallWidth, Site.Radius };
        foreach (var (dx, dz) in new[] { (1f, 0f), (0f, 1f), (-1f, 0f), (0f, -1f) })
        foreach (var boundary in boundaries)
        {
            var inside = VolcanoShape.HeightAt(Site, dx * (boundary - delta),
                dz * (boundary - delta), oldHeight);
            var outside = VolcanoShape.HeightAt(Site, dx * (boundary + delta),
                dz * (boundary + delta), oldHeight);
            Assert.True(float.IsFinite(inside) && float.IsFinite(outside));
            Assert.InRange(inside, 0f, WorldGenerationConfig.DynamicReliefCeilingHeight);
            Assert.InRange(outside, 0f, WorldGenerationConfig.DynamicReliefCeilingHeight);
            Assert.True(MathF.Abs(inside - outside) < 0.2f,
                $"cone step at radius {boundary}: {inside} to {outside}");
            if (boundary == Site.Radius) Assert.Equal(oldHeight, outside);
        }
    }

    [Fact]
    public void TheCraterFloorIsAFunnelOfPlainRockFallingTowardTheThroat()
    {
        for (var x = -(int)Site.CraterRadius; x <= Site.CraterRadius; x++)
        for (var z = -(int)Site.CraterRadius; z <= Site.CraterRadius; z++)
        {
            if (!VolcanoShape.InCrater(Site, x, z)) continue;
            var floor = VolcanoShape.CraterFloorAt(Site, x, z);
            Assert.InRange(floor, VolcanoShaft.ThroatTop(Site), Site.Floor);
            for (var y = floor - WorldGenerationConfig.VolcanoLiningThickness; y <= floor; y++)
                Assert.Equal(VolcanoCell.Lining, VolcanoShape.Classify(Site, x, y, z, floor));
        }
        // Along every ray the floor never rises toward the throat, from the rim's height down to the throat's
        foreach (var (dx, dz) in new[] { (1f, 0f), (0.6f, 0.8f), (0f, -1f), (-0.8f, 0.6f) })
        {
            var last = int.MinValue;
            for (var r = 0f; r < Site.CraterRadius; r += 0.25f)
            {
                var floor = VolcanoShape.CraterFloorAt(Site, dx * r, dz * r);
                Assert.True(floor >= last, $"the funnel rises inward at radius {r}");
                last = floor;
            }
            Assert.Equal(VolcanoShaft.ThroatTop(Site), VolcanoShape.CraterFloorAt(Site, 0f, 0f));
            Assert.Equal(Site.Floor, last);
        }
        Assert.Equal(VolcanoCell.None,
            VolcanoShape.Classify(Site, 0, Site.Floor, 0, Site.Floor - 1));
    }
}
