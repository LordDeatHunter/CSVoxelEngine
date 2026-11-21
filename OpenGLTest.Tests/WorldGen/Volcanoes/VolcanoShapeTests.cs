using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>Pure caldera geometry and classification rules; these controls need no world scan.</summary>
public sealed class VolcanoShapeTests
{
    private static readonly VolcanoSite Site = new(true, 0f, 0f, 100f, 20f, 120, 100f);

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
    public void ConeHasExactOutsideIdentityAndAssignedFlatCrater()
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
    public void TheCraterFloorIsSolidWithAMagmaRimAndNoLava()
    {
        var magma = 0;
        for (var x = -(int)Site.CraterRadius; x <= Site.CraterRadius; x++)
        for (var z = -(int)Site.CraterRadius; z <= Site.CraterRadius; z++)
        {
            if (!VolcanoShape.InCrater(Site, x, z)) continue;
            for (var y = Site.Floor - WorldGenerationConfig.VolcanoLiningThickness; y <= Site.Floor; y++)
            {
                var cell = VolcanoShape.Classify(Site, x, y, z, Site.Floor);
                Assert.True(cell is VolcanoCell.Lining or VolcanoCell.Magma, $"{cell} at {x},{y},{z}");
                if (cell == VolcanoCell.Magma)
                {
                    magma++;
                    Assert.Equal(Site.Floor, y);
                    Assert.True(VolcanoShape.OnMagmaRim(Site, x, z));
                }
            }
        }
        Assert.True(magma > 0);
        Assert.Equal(VolcanoCell.None,
            VolcanoShape.Classify(Site, 0, Site.Floor, 0, Site.Floor - 1));
    }
}
