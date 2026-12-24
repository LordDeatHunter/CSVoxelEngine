using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// Sea stacks: a sea stack raises only a shallow ocean column above the sea (the hot springs' rules are in
/// <see cref="HotSpringTests"/>).
/// </summary>
public sealed class SpringStackTests
{
    public SpringStackTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ASeaStackRaisesOnlyShallowOceanColumns()
    {
        // A real site from the pure hash
        var found = false;
        var centerX = 0;
        var centerZ = 0;
        var top = 0;
        for (var cellX = -40; cellX <= 40 && !found; cellX++)
        for (var cellZ = -40; cellZ <= 40 && !found; cellZ++)
        {
            if (!SeaStackGenerator.TryGetStack(cellX, cellZ, out centerX, out centerZ, out top)) continue;
            found = true;
        }
        Assert.True(found, "no sea stack candidate");

        var shallow = WorldGenerationConfig.SeaLevel - 3;
        Assert.Equal(top, SeaStackGenerator.TopAt(centerX, centerZ, shallow, Biome.Ocean));
        Assert.InRange(top, WorldGenerationConfig.SeaLevel + WorldFeatureConfig.SeaStackMinHeight,
            WorldGenerationConfig.SeaLevel + WorldFeatureConfig.SeaStackMaxHeight);

        // The pillar tapers: a column a block off the center sits lower
        Assert.True(SeaStackGenerator.TopAt(centerX + 1, centerZ, shallow, Biome.Ocean) < top);

        // Deep water, land and a column already above the sea are left alone
        Assert.Equal(WorldGenerationConfig.SeaLevel - 20,
            SeaStackGenerator.TopAt(centerX, centerZ, WorldGenerationConfig.SeaLevel - 20, Biome.Ocean));
        Assert.Equal(shallow, SeaStackGenerator.TopAt(centerX, centerZ, shallow, Biome.Forest));
        Assert.Equal(WorldGenerationConfig.SeaLevel + 5,
            SeaStackGenerator.TopAt(centerX, centerZ, WorldGenerationConfig.SeaLevel + 5, Biome.Ocean));
    }
}
