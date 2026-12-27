using VoxelEngine.Items;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>What a body is drawn wearing: the visible armor pieces of its equipment, and what a peer may claim over the wire.</summary>
public sealed class ArmorLookTests
{
    public ArmorLookTests() => TestContent.EnsureLoaded();

    private static ushort Id(string item) => ContentRegistry.RequireItem(item).Id;

    [Fact]
    public void ThePiecesSurviveTheWireAndAPeerCannotPutAPieceInTheWrongSlot()
    {
        var wire = new ushort[GearConfig.ArmorSlotCount];
        wire[(int)GearSlot.Feet] = Id("bronze_boots");
        wire[(int)GearSlot.Head] = Id("bronze_boots");
        wire[(int)GearSlot.Chest] = Id("flint");

        var look = ArmorLook.FromWire(wire);

        Assert.Equal(Id("bronze_boots"), look.PieceAt((int)GearSlot.Feet));
        Assert.Equal(0, look.PieceAt((int)GearSlot.Head));
        Assert.Equal(0, look.PieceAt((int)GearSlot.Chest));
        var back = new ushort[GearConfig.ArmorSlotCount];
        look.CopyTo(back);
        Assert.True(ArmorLook.FromWire(back).Equals(look));
    }
}
