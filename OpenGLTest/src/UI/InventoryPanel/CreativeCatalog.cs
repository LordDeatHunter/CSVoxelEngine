using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Items;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// GL-free browsable catalog behind creative mode: every item that exists, grouped into the
/// same pools <see cref="Inventory"/> stores into, so the panel's Blocks/Tools/Misc tabs can
/// list the whole game instead of only what the player owns. A catalog row is not held by the
/// inventory; a click grants the id through <see cref="Inventory.Add"/>. A kind held as instances
/// (a tool, a piece of gear) never stacks: its catalog row always reads 0 and only grants, and each
/// owned instance is a row of its own right under it, as on a survival tab, that only removes itself.
/// </summary>
public static class CreativeCatalog
{
    /// <summary>One catalog row: the id to grant, its display name, how many the player owns (always 0 on the
    /// row of a kind held as instances, 1 on an instance row) and, for an instance row, which instance (else 0).</summary>
    public readonly record struct CatalogEntry(ushort Id, string Name, int Count, int InstanceId = 0);

    /// <summary>
    /// Every item whose tab is <paramref name="category"/>, name-sorted, with the player's current count for
    /// each, and every owned tool or gear instance right after its kind's row. Blocks come through their
    /// <see cref="BlockItem"/>, so a fluid or an itemless block is simply absent.
    /// </summary>
    public static IReadOnlyList<CatalogEntry> Entries(InventoryCategory category, Inventory inventory)
    {
        var entries = new List<CatalogEntry>();
        foreach (var item in ItemRegistry.All)
        {
            if (InventoryTabs.TabOf(item.Id) != category) continue;
            entries.Add(new CatalogEntry(item.Id, item.Name, Inventory.IsInstanceKind(item.Id) ? 0 : inventory.CountFor(item.Id)));
        }
        foreach (var instance in inventory.ToolEntries().Concat(inventory.GearEntries()))
            if (InventoryTabs.TabOf(instance.ItemId) == category)
                entries.Add(new CatalogEntry(instance.ItemId, instance.Name, 1, instance.InstanceId));
        entries.Sort((a, b) =>
        {
            var name = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            if (name != 0) return name;
            var id = a.Id.CompareTo(b.Id);
            return id != 0 ? id : a.InstanceId.CompareTo(b.InstanceId);
        });
        return entries;
    }
}
