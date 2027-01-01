using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// Waystone scrolls as items (<see cref="WaystoneScrollItem"/>): a bound one is spent only when it discovers something,
/// and leaves its paper; an empty one does nothing. A scroll takes the materials' room, never a tool's, and keeps its
/// waystone through a save. Binding and discovering in a world are <c>WaystoneServerTests</c>.
/// </summary>
public sealed class WaystoneScrollItemTests
{
    public WaystoneScrollItemTests() => TestContent.EnsureLoaded();

    private static readonly WaystoneScrollComponent Target = new(12, 64, -300, "Kafuziro");

    private static Item Scroll => ContentRegistry.RequireItem("waystone_scroll");

    private static ItemStack Bound()
    {
        var stack = new ItemStack(1, Scroll);
        Target.WriteOn(stack);
        return stack;
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(true, true, true, false)]
    public void AScrollIsSpentForItsPaperOnlyWhenItDiscoversItsWaystone(bool bound, bool discovers, bool creative, bool spent)
    {
        var world = new StubItemUseWorld { DiscoversWaystone = discovers, IsCreative = creative };

        var result = Scroll.OnUse(new ItemUseContext(world, 4f, 1), bound ? Bound() : new ItemStack(1, Scroll));

        Assert.Equal(bound && discovers, result.Applied);
        Assert.Equal(spent ? 1 : 0, world.Consumed);
        Assert.Equal(spent ? [Scroll.UseResultId] : [], world.Handed);
    }

    [Fact]
    public void ScrollsNeverCrowdOutToolsAndKeepTheirWaystoneThroughASave()
    {
        var inventory = Inventory.Empty();
        inventory.Add(ContentRegistry.RequireItem("iron_bucket").Id, Inventory.ToolCapacity);
        Assert.False(inventory.CanAccept(ContentRegistry.RequireItem("iron_bucket").Id));
        for (var i = 0; i < 3; i++) Assert.True(inventory.AddInstance(Bound()));
        Assert.Equal(Inventory.ToolCapacity, inventory.UsedOf(InventoryCategory.Tools));

        var bytes = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() });
        var restored = Inventory.Empty();
        restored.Import(PlayerSaveCodec.TryParse(bytes)!.Inventory!);

        var scrolls = restored.ToolEntries().Where(t => t.ItemId == Scroll.Id).ToList();
        Assert.Equal(3, scrolls.Count);
        Assert.All(scrolls, s => Assert.Equal(Target, restored.GetToolStack(s.InstanceId)!.Get<WaystoneScrollComponent>()));
        Assert.Equal(Inventory.ToolCapacity, restored.UsedOf(InventoryCategory.Tools));
    }
}
