using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>The age a player has reached: earned by making a metal, never lost, the same on a server's client.</summary>
public sealed class InventoryAgeTests
{
    public InventoryAgeTests() => TestContent.EnsureLoaded();

    // Any item of the age, by its data
    private static ushort MadeOf(MaterialAge age) =>
        ItemRegistry.All.First(item => item.Age == age && Inventory.CategoryOf(item.Id) == InventoryCategory.Misc).Id;

    [Fact]
    public void AnAgeIsReachedByMakingItsMetalAndNeverGoesBack()
    {
        var inventory = Inventory.Empty();

        inventory.Add(MadeOf(MaterialAge.Steel));
        Assert.Equal(MaterialAge.Oak, inventory.Age);

        inventory.NoteMade(MadeOf(MaterialAge.Steel));
        inventory.NoteMade(MadeOf(MaterialAge.Bronze));
        Assert.Equal(MaterialAge.Steel, inventory.Age);
    }

    [Fact]
    public void ASaveKeepsTheAgeAndNotWhatWasOnlyFound()
    {
        var before = Inventory.Empty();
        before.NoteMade(MadeOf(MaterialAge.Bronze));
        before.Add(MadeOf(MaterialAge.Magmasteel));

        var after = Inventory.Empty();
        after.Import(before.Export());

        Assert.Equal(MaterialAge.Bronze, after.Age);
    }

    [Fact]
    public void ASaveFromBeforeTheAgesTakesTheBestMetalThePlayerEverHad()
    {
        var before = Inventory.Empty();
        before.Add(MadeOf(MaterialAge.Bronze));
        before.Add(MadeOf(MaterialAge.Steel));
        before.Remove(MadeOf(MaterialAge.Steel), 1);
        var data = before.Export();
        data.Age = null;

        var after = Inventory.Empty();
        after.Import(data);

        Assert.Equal(MaterialAge.Steel, after.Age);
    }

    [Fact]
    public void AForgeOnTheServerRaisesTheAgeOfTheClientThroughItsSnapshot()
    {
        var player = new ServerPlayer(1, "Smith", default);
        player.Restore(null, allowCreative: false);
        player.InventoryChanged = false;

        // A forge gives its piece as a drop: nothing but the age changes in the inventory
        player.Quests.OnCrafted(MadeOf(MaterialAge.Bronze), 1);
        Assert.True(player.InventoryChanged);

        var client = Inventory.Empty();
        client.Import(InventoryNetCodec.Decode(InventoryNetCodec.Encode(player.Inventory.Export())));
        Assert.Equal(player.Inventory.Age, client.Age);
        Assert.Equal(MaterialAge.Bronze, client.Age);
    }
}
