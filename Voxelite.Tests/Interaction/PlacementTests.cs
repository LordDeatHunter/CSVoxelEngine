using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>Which cell a right-click fills and what it may write over.</summary>
public sealed class PlacementTests
{
    public PlacementTests() => TestContent.EnsureLoaded();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    [Fact]
    public void OnlyAirFluidAndOverridableStacksAcceptAPlacement()
    {
        var snow = Block("snow");
        var full = BlockType.ById[snow]!.StackMax;

        Assert.True(Placement.CanOccupy(BlockType.Air, 0));
        Assert.True(Placement.CanOccupy(Block("water"), 0));
        Assert.True(Placement.CanOccupy(snow, 1));
        Assert.False(Placement.CanOccupy(snow, full));
        Assert.False(Placement.CanOccupy(Block("stone"), 0));
    }
}
