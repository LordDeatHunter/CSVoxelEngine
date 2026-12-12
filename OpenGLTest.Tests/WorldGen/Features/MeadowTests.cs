using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// Climate-scaled grass and flower meadows: the tuft density runs from the dry end of the climate
/// to the wet end, and every flower stands in a clump whose center is open forest.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MeadowTests : IDisposable
{
    public MeadowTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Fact]
    public void TheTuftDensityRisesWithWetness()
    {
        Assert.Equal(WorldFeatureConfig.GrassDensityDry, FoliageGenerator.GrassDensityAt(0f), 4);
        Assert.Equal(WorldFeatureConfig.GrassDensityWet, FoliageGenerator.GrassDensityAt(1f), 4);
        Assert.True(FoliageGenerator.GrassDensityAt(1f) > FoliageGenerator.GrassDensityAt(0f));
        Assert.True(FoliageGenerator.GrassDensityAt(0.5f) > FoliageGenerator.GrassDensityAt(0.25f));

        // Out-of-range wetness clamps to the ends
        Assert.Equal(FoliageGenerator.GrassDensityAt(0f), FoliageGenerator.GrassDensityAt(-1f));
        Assert.Equal(FoliageGenerator.GrassDensityAt(1f), FoliageGenerator.GrassDensityAt(2f));

        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        Assert.Equal(WorldFeatureConfig.DynamicGrassDensityDry, FoliageGenerator.GrassDensityAt(0f), 4);
        Assert.Equal(WorldFeatureConfig.DynamicGrassDensityWet, FoliageGenerator.GrassDensityAt(1f), 4);
        Assert.True(FoliageGenerator.GrassDensityAt(1f) > FoliageGenerator.GrassDensityAt(0f));
        Assert.True(FoliageGenerator.GrassDensityAt(0.5f) > FoliageGenerator.GrassDensityAt(0.25f));
        Assert.Equal(FoliageGenerator.GrassDensityAt(0f), FoliageGenerator.GrassDensityAt(-1f));
        Assert.Equal(FoliageGenerator.GrassDensityAt(1f), FoliageGenerator.GrassDensityAt(2f));
    }

    [Fact]
    public void EveryFlowerStandsInAnOpenMeadowClump()
    {
        var flower = FlowerGenerator.FlowerBlock;
        var found = 0;
        for (var cx = -8; cx <= 8; cx++)
        for (var cz = -8; cz <= 8; cz++)
        {
            var chunk = new Chunk(null!, new Vector3(cx, 0, cz), generateBlockData: true);
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                for (var y = 1; y < Chunk.Size; y++)
                {
                    if (chunk.GetLocalBlock(x, y, z) != flower) continue;
                    var worldX = (cx << Chunk.SizeShift) + x;
                    var worldZ = (cz << Chunk.SizeShift) + z;
                    // The clump reaching this column is one whose center is open forest
                    Assert.True(FlowerGenerator.TryGetFlower(worldX, worldZ),
                        $"a flower at ({worldX}, {worldZ}) is not in an open meadow clump");
                    found++;
                }
            }
        }

        Assert.True(found > 0, "no meadow flowers found near the origin");
    }

    [Fact]
    public void NoTwoFlowersTouchNotEvenDiagonally()
    {
        // Negative coordinates included, where the patch floor division matters
        var found = 0;
        for (var x = -300; x <= 300; x++)
        for (var z = -300; z <= 300; z++)
        {
            if (!FlowerGenerator.TryGetFlower(x, z)) continue;
            found++;
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
                if ((dx != 0 || dz != 0) && FlowerGenerator.TryGetFlower(x + dx, z + dz))
                    Assert.Fail($"flowers at ({x}, {z}) and ({x + dx}, {z + dz}) touch");
        }

        Assert.True(found > 0, "no flowers in the sampled square");
    }
}
