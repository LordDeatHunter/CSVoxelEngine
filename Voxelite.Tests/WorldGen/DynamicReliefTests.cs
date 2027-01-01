using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>Bounded behavioral checks of the Dynamic range, valley and knoll stage.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DynamicReliefTests
{
    [Fact]
    public void DynamicSurfaceWritersKeepTheirActualReachBelowTheCloudSlab()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var top = (int)WorldGenerationConfig.DynamicReliefCeilingHeight;
            Assert.True(SurfaceClearance.Allows(top, 1));
            Assert.False(SurfaceClearance.Allows(top, 1 + TreeGenerator.ReachUp));
            Assert.True(SurfaceClearance.Allows(top, WorldFeatureConfig.PillarMaxHeight));
            Assert.False(SurfaceClearance.Allows(top, TowerPlacement.MaxHeightAboveGround));
            Assert.True(top + 1 < WorldGenerationConfig.CloudSlabBottomY);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            Assert.True(SurfaceClearance.Allows(top, 1 + TreeGenerator.ReachUp));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }
}
