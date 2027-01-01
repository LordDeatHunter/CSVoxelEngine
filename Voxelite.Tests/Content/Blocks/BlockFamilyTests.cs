using VoxelEngine.Content.Blocks;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.Content.Blocks;

/// <summary>The block families (<see cref="BlockFamilyExpander"/>).</summary>
public sealed class BlockFamilyTests
{
    public BlockFamilyTests() => TestContent.EnsureLoaded();

    [Fact]
    public void PlainStonesPartsKeepTheNamesOlderWorldsSaved()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.Equal("stalactite", BlockType.ById[CaveFormationGenerator.HangingPart(stone, FormationPart.Tip)]!.Name);
        Assert.Equal("stalagmite", BlockType.ById[CaveFormationGenerator.StandingPart(stone, FormationPart.Tip)]!.Name);
        foreach (var rock in new[] { "sandstone", "frost_stone" })
            Assert.Equal(rock + "_stalactite",
                BlockType.ById[CaveFormationGenerator.HangingPart(ContentRegistry.RequireBlock(rock).Id, FormationPart.Tip)]!.Name);
    }
}
