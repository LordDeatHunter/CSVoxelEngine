using System;
using System.Linq;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// Puts a crucible into an <see cref="Inventory"/> <em>with its contents</em>. Taking a vessel
/// back out of a kiln has to preserve what is in it, and <see cref="Inventory.Add"/> only ever
/// hands out fresh empty tool instances.
///
/// <para>
/// The vessel is equipped exactly as a crucible lifted off the ground (see
/// <see cref="Inventory.AddLifted"/>): into the hand, in the selected slot when that is empty.
/// </para>
///
/// <para>
/// This lives outside <see cref="Inventory"/> deliberately: the inventory knows nothing about
/// molten metal, and a crucible is the only item so far whose pickup carries state. It leans on
/// the one documented guarantee the tool pool gives — instance ids are handed out increasing and
/// never reused — to find the instance <see cref="Inventory.AddLifted"/> just created.
/// </para>
/// </summary>
public static class CrucibleInventory
{
    /// <summary>
    /// Adds one crucible of <paramref name="crucibleId"/> and writes <paramref name="contents"/>
    /// onto the new instance. Returns that stack, or null when the tools pool is full — in which
    /// case nothing was added and the caller must keep the vessel where it was.
    /// </summary>
    public static ItemStack? Add(Inventory inventory, ushort crucibleId, CrucibleComponent contents)
    {
        var template = new ItemStack(0, crucibleId);
        template.Set(contents);
        if (!inventory.AddLifted(template)) return null;

        // Increasing, never-reused instance ids: the highest of this item id is the one just made
        var rows = inventory.ToolEntries().Where(r => r.ItemId == crucibleId).ToArray();
        if (rows.Length == 0) return null;
        var newest = rows.Max(r => r.InstanceId);

        var stack = inventory.GetToolStack(newest);
        stack?.Set(contents);
        return stack;
    }

    /// <summary>
    /// What the crucible in <paramref name="inventory"/>'s hand holds, for drawing it in that hand: its contents and
    /// how full of molten metal it is (0..1 of its capacity). False, with nothing out, when the hand holds no crucible.
    /// </summary>
    public static bool TryHeld(Inventory inventory, out CrucibleComponent contents, out float molten01) =>
        TryIn(inventory, inventory.HeldItem, inventory.SelectedToolInstance, out contents, out molten01);

    /// <summary>As <see cref="TryHeld"/> for the vessel in the offhand, whichever hand is selected: a tap fills it.</summary>
    public static bool TryOffhand(Inventory inventory, out CrucibleComponent contents, out float molten01) =>
        TryIn(inventory, inventory.OffhandItem, inventory.OffhandToolInstance, out contents, out molten01);

    private static bool TryIn(Inventory inventory, Item? item, int instance, out CrucibleComponent contents,
        out float molten01)
    {
        contents = default;
        molten01 = 0f;
        if (item is not CrucibleItem crucible || inventory.GetToolStack(instance) is not { } stack) return false;
        contents = stack.Get<CrucibleComponent>();
        molten01 = crucible.CrucibleCapacityMl > 0
            ? Math.Clamp(contents.MoltenMl / (float)crucible.CrucibleCapacityMl, 0f, 1f)
            : 0f;
        return true;
    }
}
