using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>
/// The inventory wire codec: the mirror a client imports must match the server's inventory, since
/// the server owns it.
/// </summary>
public sealed class InventoryNetCodecTests
{
    public InventoryNetCodecTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AnInventoryRoundTripsThroughTheCodec()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var source = TestInventory.Stocked();
        source.Add(stone, 5);
        source.Select(2);
        var data = source.Export();

        var decoded = InventoryNetCodec.Decode(InventoryNetCodec.Encode(data));

        Assert.Equal(data.SelectedIndex, decoded.SelectedIndex);
        Assert.NotNull(decoded.Blocks);
        Assert.Equal(data.Blocks!.Count, decoded.Blocks!.Count);
        for (var i = 0; i < data.Blocks.Count; i++)
        {
            Assert.Equal(data.Blocks[i].Name, decoded.Blocks[i].Name);
            Assert.Equal(data.Blocks[i].Count, decoded.Blocks[i].Count);
        }
    }

    [Fact]
    public void AStaffsCirclesSurviveTheServerSnapshot()
    {
        var staff = ContentRegistry.RequireItem("crystal_staff");
        var source = Inventory.Empty();
        Assert.True(source.Add(staff.Id));
        var instance = source.ToolEntries().Single(t => t.ItemId == staff.Id).InstanceId;
        var circles = default(StaffCirclesComponent).With(2, SpellCircle.Of(ArcanaRegistry.Catalog.Base[0]));
        var selected = new StaffComponent(2);
        source.GetToolStack(instance)!.Set(circles);
        source.GetToolStack(instance)!.Set(selected);

        var mirror = Inventory.Empty();
        mirror.Import(InventoryNetCodec.Decode(InventoryNetCodec.Encode(source.Export())));

        Assert.Equal(circles, mirror.GetToolStack(instance)!.Get<StaffCirclesComponent>());
        Assert.Equal(selected, mirror.GetToolStack(instance)!.Get<StaffComponent>());
    }

    [Fact]
    public void DiscoveredWaystonesSurviveTheServerSnapshot()
    {
        var source = Inventory.Empty();
        source.Waystones.Add(10, 64, -3, "Kafuziro");
        source.Waystones.Add(-200, -400, 7, "Home");

        var mirror = Inventory.Empty();
        mirror.Import(InventoryNetCodec.Decode(InventoryNetCodec.Encode(source.Export())));

        Assert.Equal(source.Waystones.Entries, mirror.Waystones.Entries);
    }
}
