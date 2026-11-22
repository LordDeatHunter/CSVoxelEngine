using System.Collections.Generic;
using VoxelEngine.Content.Spells;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic;

/// <summary>
/// What binding a spell costs in reagent items, GL-free: a reagent is paid for once, when it enters a slot.
/// Rebinding a slot keeps the reagents its bound spell already holds and owes only the ones that are new;
/// clearing a slot or dropping a reagent refunds nothing.
/// </summary>
internal static class ReagentCost
{
    /// <summary>
    /// The items owed to bind <paramref name="next"/> into a slot that holds <paramref name="bound"/> (null
    /// when it is unbound), by item id: every reagent of <paramref name="next"/> not matched, one for one by
    /// key, by a reagent of <paramref name="bound"/>.
    /// </summary>
    public static Dictionary<ushort, int> Owed(SpellDesign next, SpellDesign? bound)
    {
        var paid = new Dictionary<string, int>();
        if (bound != null)
        {
            foreach (var part in bound.AllParts)
                if (part.Kind == SpellPartKind.Reagent) paid[part.Key] = paid.GetValueOrDefault(part.Key) + 1;
        }

        var owed = new Dictionary<ushort, int>();
        foreach (var part in next.AllParts)
        {
            if (part.Kind != SpellPartKind.Reagent) continue;
            if (paid.GetValueOrDefault(part.Key) > 0)
            {
                paid[part.Key]--;
                continue;
            }
            owed[part.ItemId] = owed.GetValueOrDefault(part.ItemId) + part.ItemCount;
        }
        return owed;
    }

    /// <summary>Whether <paramref name="inventory"/> holds everything in <paramref name="owed"/>.</summary>
    public static bool CanPay(Inventory inventory, Dictionary<ushort, int> owed)
    {
        foreach (var (id, count) in owed)
            if (inventory.CountFor(id) < count) return false;
        return true;
    }

    /// <summary>Takes <paramref name="owed"/> out of <paramref name="inventory"/>; check <see cref="CanPay"/> first.</summary>
    public static void Pay(Inventory inventory, Dictionary<ushort, int> owed)
    {
        foreach (var (id, count) in owed)
            inventory.Remove(id, count);
    }
}
