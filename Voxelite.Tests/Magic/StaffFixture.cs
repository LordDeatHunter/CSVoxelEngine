using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>Builds a player holding a real staff, optionally with a circle bound in one slot.</summary>
internal static class StaffFixture
{
    /// <summary>A shipped staff by its file name.</summary>
    public static StaffItem Staff(string name) => (StaffItem)ContentRegistry.RequireItem(name);

    /// <summary>An empty inventory with a new <paramref name="staffName"/> in hand, nothing bound.</summary>
    public static Inventory Holding(string staffName, out StaffItem staff, out ItemStack stack)
    {
        var inventory = Inventory.Empty();
        Hold(inventory, staffName, out staff, out stack);
        return inventory;
    }

    /// <summary>Adds a new <paramref name="staffName"/> to <paramref name="inventory"/> and takes it in hand, nothing bound.</summary>
    public static void Hold(Inventory inventory, string staffName, out StaffItem staff, out ItemStack stack)
    {
        staff = Staff(staffName);
        Assert.True(inventory.Add(staff.Id));
        var instance = inventory.Tools.Last().InstanceId;
        var slot = Enumerable.Range(0, Inventory.SlotCount).FirstOrDefault(i => inventory.ToolInstanceAt(i) == instance, -1);
        if (slot < 0)
        {
            slot = 0;
            Assert.True(inventory.EquipTool(slot, instance));
        }
        inventory.Select(slot);
        stack = inventory.GetToolStack(instance)!;
    }

    /// <summary>Binds the circle written as <paramref name="text"/> into <paramref name="slot"/> of the held staff for
    /// free and returns what that staff casts it as.</summary>
    public static SpellReading Bind(Inventory inventory, int slot, string text)
    {
        Assert.True(SpellCircle.TryParse(text, out var circle), $"'{text}' is no circle");
        Assert.Equal(CircleVerdict.Ok, HeldCircles.TryBind(inventory, slot, circle, creative: true));
        Assert.True(CircleCompiler.TryCompile(circle, out var reading, out _));
        return HeldStaff.TryGet(inventory, out var staff, out _) ? staff.Arcana.Favor(reading) : reading;
    }

    /// <summary>A context for <paramref name="inventory"/> with a full mana pool.</summary>
    public static PlayerContext Player(Inventory inventory, bool creative = false) =>
        new(inventory) { Health = new PlayerHealth(), IsCreative = creative };
}
