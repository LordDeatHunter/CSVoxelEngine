using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction.Upgrades;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Sawing (a recipe naming the workbench's <c>saw</c> upgrade): it crafts only beside a workbench that carries a saw,
/// never by hand and never with a saw merely carried; any saw sets the upgrade; the handsaw has nothing to wear out but a
/// worn one in an old save still loads; and a log sawn gives what its stump split gives.
/// </summary>
public sealed class SawingTests
{
    public SawingTests() => TestContent.EnsureLoaded();

    private static ushort Saw => ContentRegistry.RequireItem("bronze_handsaw").Id;
    private static ushort Plank => ContentRegistry.RequireItem("plank").Id;
    private static ushort Log => ContentRegistry.RequireBlock("oak_log").Id;
    private static CraftingRecipe Sawing => ContentRegistry.RecipeByName("plank")!;

    [Fact]
    public void SawingNeedsAWorkbenchCarryingASawNotASawInTheBag()
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(Log, 2));
        Assert.True(inventory.Add(Saw));
        var upgrade = Assert.IsType<StationUpgrade>(Sawing.Upgrade);

        Assert.False(inventory.TryCraft(Sawing));
        inventory.NearStations.Add(Sawing.StationId);
        Assert.False(inventory.TryCraft(Sawing));

        inventory.NearStations.Add(StationUpgrade.Key(Sawing.StationId, upgrade.Index));
        Assert.True(inventory.TryCraft(Sawing));
        Assert.Equal(1, inventory.CountFor(Log));
        Assert.Equal(Sawing.ResultCount, inventory.CountFor(Plank));
        Assert.Equal(1, inventory.CountFor(Saw));
    }

    [Fact]
    public void EverySawSetsTheSawUpgrade()
    {
        var upgrade = Sawing.Upgrade!;
        var station = BlockType.ById[Sawing.StationId]!;
        Assert.NotNull(upgrade.Tag);
        foreach (var saw in ContentRegistry.Tags[upgrade.Tag!])
            Assert.Same(upgrade, StationUpgrades.For(station.Upgrades, saw));
        Assert.Same(upgrade, StationUpgrades.For(station.Upgrades, upgrade.ItemId));
    }

    [Fact]
    public void AWornHandsawFromAnOldSaveStillLoads()
    {
        var dropped = new List<string>();
        var saved = new PlayerSaveData.ToolData { Name = SaveNames.NameOf(Saw), UsesLeft = 3, MaxUses = 128 };
        var restored = InventorySaveCodec.ImportInstance(7, saved, dropped);
        Assert.NotNull(restored);
        Assert.Empty(dropped);
        Assert.Equal(Saw, restored!.DefinitionId);
    }

    [Fact]
    public void SawingALogYieldsWhatSplittingItOnAStumpDoes()
    {
        // The saw is a convenience, not a better yield: a log cut at the bench gives the planks its stump split gives
        var split = BlockType.ById[Log]!.SplitLoot!;
        var rolled = new List<ushort>();
        split.Roll(new VoxelEngine.Content.Loot.LootContext(0, 0, 0), rolled);
        Assert.Equal(rolled.Count(id => id == Plank), Sawing.ResultCount);
    }
}
