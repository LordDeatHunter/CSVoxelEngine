using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>The swamp and mangrove rules.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WetlandTests
{
    public WetlandTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData("mangrove", "mangrove_log", "mangrove_leaves")]
    [InlineData("swamp_oak", "swamp_oak_log", "swamp_oak_leaves")]
    public void FellingAndLeafDecayResolveTheWetlandTreesOwnSpecies(string name, string log, string leaves)
    {
        var species = TreeSpeciesRegistry.Require(name);
        Assert.Same(species, TreeSpeciesRegistry.ForBlock(ContentRegistry.RequireBlock(log).Id));
        Assert.Same(species, TreeSpeciesRegistry.ForBlock(ContentRegistry.RequireBlock(leaves).Id));
    }
}
