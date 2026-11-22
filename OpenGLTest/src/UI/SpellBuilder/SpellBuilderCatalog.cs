using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.SpellBuilder;

/// <summary>
/// What the workbench offers: per rune shelf the registry's parts of that kind the player knows
/// (<see cref="KnownSpellParts.Knows"/>, the one known-part rule) and how many there are in all, and the
/// reagents whose items the player holds. GL-free.
/// </summary>
public static class SpellBuilderCatalog
{
    /// <summary>The rune shelves, top to bottom: element, form, on hit, modifier.</summary>
    public static readonly SpellPartKind[] Shelves =
    [
        SpellPartKind.Element, SpellPartKind.Shape, SpellPartKind.Trigger, SpellPartKind.Modifier,
    ];

    /// <summary>The known parts of <paramref name="kind"/>, ordered by key (ordinal). Allocates: call it on a rebuild only.</summary>
    public static IReadOnlyList<SpellPart> Known(SpellPartKind kind, Inventory inventory, bool creative) =>
        SpellPartRegistry.All
            .Where(p => p.Kind == kind && KnownSpellParts.Knows(inventory, p, creative))
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToArray();

    /// <summary>How many parts of <paramref name="kind"/> there are, known or not: what a shelf's undiscovered tiles count.</summary>
    public static int Total(SpellPartKind kind)
    {
        var count = 0;
        foreach (var part in SpellPartRegistry.All)
            if (part.Kind == kind) count++;
        return count;
    }

    /// <summary>
    /// Fills <paramref name="into"/> (cleared first) with the reagents a bind could pay for now: those whose
    /// item <paramref name="inventory"/> holds enough of (every reagent for a creative player), in key order.
    /// </summary>
    public static void HeldReagents(Inventory inventory, bool creative, List<SpellPart> into)
    {
        into.Clear();
        foreach (var part in SpellPartRegistry.All)
        {
            if (part.Kind != SpellPartKind.Reagent) continue;
            if (creative || inventory.CountFor(part.ItemId) >= part.ItemCount) into.Add(part);
        }
        into.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
    }
}
