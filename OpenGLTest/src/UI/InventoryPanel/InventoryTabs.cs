using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Items;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// Which panel tab lists an item and what a tab lists, apart from how the item is stored. A pool
/// (<see cref="Inventory.CategoryOf"/>) decides whether an id is a counted stack or an instance that carries its own
/// state (a lantern's fuel, a tool's wear); a tab (<see cref="TabOf"/>) is only where the panel shows it, so moving an
/// item between tabs changes <see cref="Item.TabCategory"/> and nothing in the storage, the saves or the network.
/// </summary>
public static class InventoryTabs
{
    /// <summary>One listed row: the id, its name, how many the player holds and, for an instance, which one (else 0).</summary>
    public readonly record struct TabRow(ushort Id, string Name, int Count, int InstanceId);

    /// <summary>The tab that lists an id, or null when it is not collectable (see <see cref="Inventory.CategoryOf"/>).</summary>
    public static InventoryCategory? TabOf(ushort id)
    {
        if (Inventory.CategoryOf(id) == null) return null;
        return BlockType.ById[id] != null ? InventoryCategory.Blocks : ItemRegistry.TryGet(id)?.TabCategory;
    }

    /// <summary>
    /// Everything the player holds that one of <paramref name="tabs"/> lists, counted stacks and instances together,
    /// grouped by category in <paramref name="tabs"/>' order and name-sorted inside each (the fuller stack first, an
    /// older instance before a newer one). Recipes are not items, so the Crafting category lists nothing.
    /// </summary>
    public static IReadOnlyList<TabRow> Entries(Inventory inventory, IReadOnlyList<InventoryCategory> tabs)
    {
        var rows = new List<(int Group, TabRow Row)>();
        foreach (var pool in new[] { InventoryCategory.Blocks, InventoryCategory.Misc })
            foreach (var stack in inventory.StackEntries(pool))
                if (GroupOf(stack.Id, tabs) is { } group)
                    rows.Add((group, new TabRow(stack.Id, stack.Name, stack.Count, 0)));
        foreach (var instance in inventory.ToolEntries().Concat(inventory.GearEntries()))
            if (GroupOf(instance.ItemId, tabs) is { } group)
                rows.Add((group, new TabRow(instance.ItemId, instance.Name, 1, instance.InstanceId)));
        rows.Sort((a, b) =>
        {
            if (a.Group != b.Group) return a.Group.CompareTo(b.Group);
            var name = string.Compare(a.Row.Name, b.Row.Name, StringComparison.OrdinalIgnoreCase);
            if (name != 0) return name;
            var count = b.Row.Count.CompareTo(a.Row.Count);
            return count != 0 ? count : a.Row.InstanceId.CompareTo(b.Row.InstanceId);
        });
        return rows.ConvertAll(r => r.Row);
    }

    /// <summary>The place of <paramref name="id"/>'s category in <paramref name="tabs"/>, or null when none of them
    /// lists it: the group a combined list sorts it into.</summary>
    public static int? GroupOf(ushort id, IReadOnlyList<InventoryCategory> tabs)
    {
        if (TabOf(id) is not { } tab) return null;
        for (var i = 0; i < tabs.Count; i++)
            if (tabs[i] == tab)
                return i;
        return null;
    }
}
