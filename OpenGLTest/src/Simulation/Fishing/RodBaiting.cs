using System.Collections.Generic;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// The bait menu's rules, GL-free and shared by singleplayer, the server and a client's prediction: which bait an
/// inventory holds, and putting it on (or taking it off) the selected rod's hook (<see cref="RodBait"/>). Equipping
/// moves every unit of that bait out of the inventory onto the rod, after the bait already there goes back.
/// </summary>
public static class RodBaiting
{
    /// <summary>Every bait kind <paramref name="inventory"/> holds (an item whose JSON makes it <c>bait</c>), with its
    /// count, in id order.</summary>
    public static List<(ushort Id, int Count)> BaitsIn(Inventory inventory)
    {
        var baits = new List<(ushort Id, int Count)>();
        foreach (var (id, count) in inventory.Misc)
            if (count > 0 && RodBait.ProfileOf(id) != null) baits.Add((id, count));
        foreach (var (id, count) in inventory.Blocks)
            if (count > 0 && RodBait.ProfileOf(id) != null) baits.Add((id, count));
        baits.Sort((a, b) => a.Id.CompareTo(b.Id));
        return baits;
    }

    /// <summary>
    /// Puts every <paramref name="baitId"/> <paramref name="inventory"/> holds on the hook of its selected rod, or with
    /// <paramref name="baitId"/> 0 takes the bait off. The rod's old bait goes back into the inventory first. False,
    /// changing nothing, when the main hand holds no rod, <paramref name="baitId"/> is no bait or none is held, there is
    /// nothing to take off, or the old bait would not fit back.
    /// </summary>
    public static bool Apply(Inventory inventory, ushort baitId)
    {
        if (RodBait.HeldRod(inventory) is not { } rod) return false;
        var old = RodBait.Of(rod);
        var count = 0;
        if (baitId != 0)
        {
            if (RodBait.ProfileOf(baitId) == null) return false;
            count = inventory.CountFor(baitId);
            if (count <= 0) return false;
        }
        else if (!old.IsBaited) return false;
        if (old.IsBaited && !Fits(inventory, old)) return false;

        if (old.IsBaited) inventory.Add(old.BaitId, old.Count, autoEquip: false);
        if (baitId != 0) count = inventory.Remove(baitId, inventory.CountFor(baitId));
        rod.Set(baitId == 0 ? default : new RodBait(baitId, count));
        return true;
    }

    /// <summary>Eats one bait off <paramref name="rod"/>'s hook (a fish landed), leaving it bare after the last.</summary>
    public static void Consume(ItemStack rod)
    {
        var bait = RodBait.Of(rod);
        if (!bait.IsBaited) return;
        rod.Set(bait.Count > 1 ? bait with { Count = bait.Count - 1 } : default);
    }

    // Whether the bait coming off the hook fits back into its pool (equipping the same kind again frees its own units)
    private static bool Fits(Inventory inventory, RodBait bait)
    {
        if (Inventory.CategoryOf(bait.BaitId) is not { } category) return false;
        return Inventory.CapacityOf(category) - inventory.UsedOf(category) >= bait.Count;
    }
}
