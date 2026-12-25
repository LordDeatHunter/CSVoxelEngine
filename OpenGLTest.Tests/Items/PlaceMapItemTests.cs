using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Maps;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// The map items (<see cref="ItemUseAction.MarkPlace"/> / <see cref="PlaceMapItem"/>): a use asks the world to read the map
/// for its own kind of place and its own item, claims the click when the read starts and nothing when it cannot, and
/// never spends the map itself (the read spends it once a place is found, <see cref="MapReadings"/>). A map's use ends
/// the hold, so holding the button reads one map, not one per repeat.
/// </summary>
public sealed class PlaceMapItemTests
{
    public PlaceMapItemTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData("tower_map", MapPlace.Tower)]
    [InlineData("volcano_map", MapPlace.Volcano)]
    [InlineData("pyramid_map", MapPlace.Pyramid)]
    [InlineData("lost_garden_map", MapPlace.LostGarden)]
    public void AUseReadsTheMapForItsOwnKindOfPlace(string name, MapPlace place)
    {
        var map = ContentRegistry.RequireItem(name);
        var world = new StubItemUseWorld();

        Assert.True(map.OnUse(new ItemUseContext(world, 4f, 0), null).Applied);

        Assert.Equal((place, map.Id), Assert.Single(world.MarkPlaceCalls));
        Assert.Equal(0, world.Consumed);
        Assert.True(map.UseEndsHold);
    }

    [Fact]
    public void AReadThatCannotStartClaimsNothingAndSpendsNothing()
    {
        var world = new StubItemUseWorld { ReadStarts = false };

        Assert.False(ContentRegistry.RequireItem("volcano_map").OnUse(new ItemUseContext(world, 4f, 0), null).Applied);
        Assert.Equal(0, world.Consumed);
    }
}
