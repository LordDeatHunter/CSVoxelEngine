using VoxelEngine.Networking;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Dungeons;

/// <summary>A player's dungeon marks (<see cref="DungeonDiscovery"/>, <see cref="DungeonMarks"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DungeonDiscoveryTests
{
    public DungeonDiscoveryTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    [Fact]
    public void TheMarksSurviveTheSaveAndTheInventorySnapshot()
    {
        var inventory = Inventory.Empty();
        inventory.DungeonMarks.Add(new DungeonMark("goblin_hideout", -215, -143));
        inventory.DungeonMarks.Add(new DungeonMark("goblin_hideout", 400, 12));

        var restored = Inventory.Empty();
        restored.Import(InventoryNetCodec.Decode(InventoryNetCodec.Encode(inventory.Export())));
        Assert.Equal(inventory.DungeonMarks.Items, restored.DungeonMarks.Items);
    }
}
