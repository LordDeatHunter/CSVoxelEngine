using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Items;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// GL-free browsable catalog behind creative mode: every item that exists, grouped into the
/// same categories the panel's filter chips toggle, so the inventory list can show the whole game instead of only
/// what the player owns. A catalog row is not held by the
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
    /// Every item whose tab is one of <paramref name="categories"/>, grouped in their order and name-sorted inside each,
    /// with the player's current count for each, and every owned tool or gear instance right after its kind's row.
    /// Blocks come through their <see cref="BlockItem"/>, so a fluid or an itemless block is simply absent, and
    /// hot metal and the filled barrel are left out: they would list the same thing twice.
    /// </summary>
    public static IReadOnlyList<CatalogEntry> Entries(IReadOnlyList<InventoryCategory> categories, Inventory inventory)
    {
        var entries = new List<(int Group, CatalogEntry Entry)>();
        foreach (var item in ItemRegistry.All)
        {
            if (HotMetals.IsHot(item.Id) || BlockType.ById[item.Id] is { FilledFormOf: not 0 } || InventoryTabs.GroupOf(item.Id, categories) is not { } group) continue;
            entries.Add((group, new CatalogEntry(item.Id, item.Name,
                Inventory.IsInstanceKind(item.Id) ? 0 : inventory.CountFor(item.Id))));
        }
        foreach (var instance in inventory.ToolEntries().Concat(inventory.GearEntries()))
            if (InventoryTabs.GroupOf(instance.ItemId, categories) is { } group)
                entries.Add((group, new CatalogEntry(instance.ItemId, instance.Name, 1, instance.InstanceId)));
        entries.Sort((a, b) =>
        {
            if (a.Group != b.Group) return a.Group.CompareTo(b.Group);
            var name = string.Compare(a.Entry.Name, b.Entry.Name, StringComparison.OrdinalIgnoreCase);
            if (name != 0) return name;
            var id = a.Entry.Id.CompareTo(b.Entry.Id);
            return id != 0 ? id : a.Entry.InstanceId.CompareTo(b.Entry.InstanceId);
        });
        return entries.ConvertAll(e => e.Entry);
    }
}
