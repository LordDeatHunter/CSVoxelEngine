using System.Linq;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>What a body is drawn wearing: the visible armor pieces and the eyewear of its equipment, and what a peer may claim over the wire.</summary>
public sealed class ArmorLookTests
{
    public ArmorLookTests() => TestContent.EnsureLoaded();

    private static ushort Id(string item) => ContentRegistry.RequireItem(item).Id;

    [Fact]
    public void ThePiecesSurviveTheWireAndAPeerCannotPutAPieceInTheWrongSlot()
    {
        var wire = new ushort[ArmorLook.IdCount];
        wire[(int)GearSlot.Feet] = Id("bronze_boots");
        wire[(int)GearSlot.Head] = Id("bronze_boots");
        wire[(int)GearSlot.Chest] = Id("flint");
        wire[ArmorLook.EyewearIndex] = Id("goggles");

        var look = ArmorLook.FromWire(wire);

        Assert.Equal(Id("bronze_boots"), look.PieceAt((int)GearSlot.Feet));
        Assert.Equal(0, look.PieceAt((int)GearSlot.Head));
        Assert.Equal(0, look.PieceAt((int)GearSlot.Chest));
        var back = new ushort[ArmorLook.IdCount];
        look.CopyTo(back);
        Assert.True(ArmorLook.FromWire(back).Equals(look));
        Assert.Equal(((GearItem)ContentRegistry.RequireItem("goggles")).Info.Eyewear, look.Eyewear);
        wire[ArmorLook.EyewearIndex] = Id("copper_ring");
        Assert.Null(ArmorLook.FromWire(wire).Eyewear);
    }

    [Fact]
    public void TheFirstAccessoryOnTheEyesShowsInPlaceOfTheCharactersOwnEyewearAndTheLookIsKept()
    {
        var inventory = Inventory.Empty();
        var own = PlayerLook.Default.With(LookSlot.Eyewear, "round").With(LookColor.Eyewear, new Rgba(1, 2, 3));
        var saved = own.Save();
        Assert.Same(own, own.WearingEyewear(ArmorLook.From(inventory.Equipment).Eyewear));

        // A ring first, which is on no eyes, then two that are
        foreach (var item in new[] { "copper_ring", "night_vision_goggles", "goggles" })
        {
            inventory.Add(Id(item), 1);
            Assert.True(inventory.Equipment.TryEquipAuto(inventory.GearEntries().Single(gear => gear.ItemId == Id(item)).InstanceId));
        }

        var worn = ArmorLook.From(inventory.Equipment);
        var shown = own.WearingEyewear(worn.Eyewear);
        Assert.Equal(((GearItem)ContentRegistry.RequireItem("night_vision_goggles")).Info.Eyewear, shown.Style(LookSlot.Eyewear));
        Assert.Null(shown.Picked(LookColor.Eyewear));
        Assert.Equal(saved, own.Save());
    }
}
