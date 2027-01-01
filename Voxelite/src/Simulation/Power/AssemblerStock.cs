using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// What an assembler's chests hold for one craft: consumed ingredients are plain stacks, never an item with a state of
/// its own, and a tool the recipe wears (<see cref="CraftingRecipe.Ingredient.IsTool"/>) is any instance of it, counted and
/// spent in uses, the first in the chests first; one that wears out is gone.
/// </summary>
internal static class AssemblerStock
{
    /// <summary>The first ingredient of one craft the chests hold too little of and how many are missing, or null when they
    /// hold them all.</summary>
    internal static (ushort Id, int Count)? Short(IReadOnlyList<ChestState> chests, IReadOnlyList<CraftingRecipe.Ingredient> needs)
    {
        foreach (var need in needs)
            if (need.Units - chests.Sum(chest => Held(chest, need)) is > 0 and var missing)
                return (need.AcceptedIds[0], need.IsTool ? 1 : missing);
        return null;
    }

    /// <summary>Takes one craft's ingredients out of the chests and wears its tools; false, taking nothing, while they
    /// hold too little of any (<see cref="Short"/>).</summary>
    internal static bool TrySpend(IReadOnlyList<ChestState> chests, IReadOnlyList<CraftingRecipe.Ingredient> needs)
    {
        if (Short(chests, needs) != null) return false;
        foreach (var need in needs)
        {
            var left = need.Units;
            foreach (var chest in chests)
                for (var slot = 0; slot < chest.SlotCount && left > 0; slot++)
                {
                    var stock = StockIn(chest[slot], need);
                    if (stock <= 0) continue;
                    var taken = Math.Min(left, stock);
                    chest.Set(slot, need.IsTool ? Worn(chest[slot], taken) : chest[slot] with { Count = stock - taken });
                    left -= taken;
                }
        }
        return true;
    }

    private static int Held(ChestState chest, CraftingRecipe.Ingredient need)
    {
        var held = 0;
        for (var slot = 0; slot < chest.SlotCount; slot++)
            held += StockIn(chest[slot], need);
        return held;
    }

    // What the slot has of the ingredient, in items or in uses of a tool
    private static int StockIn(ChestSlot slot, CraftingRecipe.Ingredient need)
    {
        if (slot.IsEmpty || !need.Accepts(slot.Id)) return 0;
        if (need.IsTool) return slot.Instance?.Get<DurabilityComponent>().UsesLeft ?? 0;
        return slot.Instance == null ? slot.Count : 0;
    }

    private static ChestSlot Worn(ChestSlot slot, int uses) => slot.Instance!.Damage(uses) ? ChestSlot.Empty : slot;
}
