using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Electricity;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Building;

/// <summary>One part a right-click puts into a site: <paramref name="Count"/> of <paramref name="Id"/> for the recipe's part
/// <paramref name="Part"/>, after giving back what is in there when it <paramref name="Swaps"/>.</summary>
public readonly record struct SiteMove(int Part, ushort Id, int Count, bool Swaps);

/// <summary>
/// What one right-click does to a building site, worked out before anything moves: the click carries out exactly this and
/// the sign beside the site says exactly this. Every part without a choice goes in as far as the player carries it; a part
/// that takes any of several (a tag) only takes the one in hand, and another one in hand replaces what is in. GL-free.
/// </summary>
public static class SiteFill
{
    /// <summary>What a right-click of the owner of <paramref name="inventory"/> would put in; a
    /// <paramref name="creative"/> player carries everything.</summary>
    public static List<SiteMove> Plan(BuildingSite site, Inventory inventory, bool creative)
    {
        List<SiteMove> moves = [];
        for (var i = 0; i < site.Recipe.Ingredients.Length; i++)
        {
            var part = site.Recipe.Ingredients[i];
            var id = part.HasAlternatives ? HeldMember(inventory, part) : part.AcceptedIds[0];
            if (id == 0) continue;
            var swaps = site.MemberIn(i) is not 0 and var member && member != id;
            var need = part.Count - (swaps ? 0 : site.CountIn(i));
            var count = creative ? need : Math.Min(need, inventory.CountFor(id));
            if (count > 0) moves.Add(new SiteMove(i, id, count, swaps));
        }
        return moves;
    }

    /// <summary>Whether <paramref name="moves"/> bring the last part in.</summary>
    public static bool Completes(BuildingSite site, List<SiteMove> moves)
    {
        for (var i = 0; i < site.Recipe.Ingredients.Length; i++)
        {
            var had = site.CountIn(i);
            foreach (var move in moves)
                if (move.Part == i) had = (move.Swaps ? 0 : had) + move.Count;
            if (had < site.Recipe.Ingredients[i].Count) return false;
        }
        return true;
    }

    /// <summary>The one of the part's choices the player holds, in the main hand before the offhand, or 0.</summary>
    public static ushort HeldMember(Inventory inventory, in CraftingRecipe.Ingredient part)
    {
        var main = inventory.IdAt(inventory.SelectedIndex);
        if (main != 0 && inventory.CountAt(inventory.SelectedIndex) > 0 && part.Accepts(main)) return main;
        return inventory.OffhandId is not 0 and var off && inventory.OffhandCount > 0 && part.Accepts(off) ? off : (ushort)0;
    }

    /// <summary>
    /// Carries out <paramref name="moves"/>: the new parts leave <paramref name="inventory"/> (unless the player is
    /// <paramref name="creative"/>), and what a swap takes out goes back into it, as far as it has room; the rest is
    /// <paramref name="spill"/>ed.
    /// </summary>
    internal static void Apply(BuildingSite site, List<SiteMove> moves, Inventory inventory, bool creative,
        Action<ItemStack> spillInstance, Action<ushort, int> spill)
    {
        foreach (var move in moves)
        {
            var part = site.Recipe.Ingredients[move.Part];
            var (counted, instances) = move.Swaps ? site.TakeOut(part.Accepts) : ([], []);
            Bring(site, move, inventory, creative);
            foreach (var (id, count) in counted)
                if (inventory.AddUpTo(id, count, autoEquip: false) is var took && took < count)
                    spill(id, count - took);
            foreach (var stack in instances)
                if (!inventory.AddInstance(stack))
                    spillInstance(stack);
        }
    }

    private static void Bring(BuildingSite site, in SiteMove move, Inventory inventory, bool creative)
    {
        var id = move.Id;
        if (!Inventory.IsInstanceKind(id))
        {
            site.Put(id, creative ? move.Count : inventory.Remove(id, move.Count));
            return;
        }
        if (creative)
        {
            for (var i = 0; i < move.Count; i++) site.Put(new ItemStack(0, id));
            return;
        }
        // The emptiest battery first: what a machine is built from keeps no charge
        foreach (var stack in inventory.Tools.Where(t => t.DefinitionId == id).OrderBy(BatteryCharges.Of).Take(move.Count).ToArray())
            if (inventory.RemoveTool(stack.InstanceId))
                site.Put(stack);
    }
}
