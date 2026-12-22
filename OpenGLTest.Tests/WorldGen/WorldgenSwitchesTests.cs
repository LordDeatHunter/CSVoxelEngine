using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// <see cref="WorldgenSwitches"/>: <c>VOXEL_WORLDGEN_OFF</c> switches off exactly the features it names, in any case and
/// with spaces round the commas, and nothing when it is unset or empty.
/// </summary>
public sealed class WorldgenSwitchesTests
{
    [Fact]
    public void OnlyTheNamedFeaturesAreOff()
    {
        var off = WorldgenSwitches.Parse("trees, NoiseCaves,");

        Assert.True(WorldgenSwitches.IsListed(off, "Trees"));
        Assert.True(WorldgenSwitches.IsListed(off, "NoiseCaves"));
        Assert.False(WorldgenSwitches.IsListed(off, "WormCaves"));
        Assert.False(WorldgenSwitches.IsListed(off, "NoiseCave"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void NothingIsOffUnset(string? value) => Assert.Empty(WorldgenSwitches.Parse(value));
}
