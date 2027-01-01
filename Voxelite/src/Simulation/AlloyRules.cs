using System;
using System.Collections.Generic;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation;

/// <summary>
/// The pure vessel rules a kiln runs, GL-free and registry-free (the alloy recipes are passed in; <see cref="KilnManager"/>
/// hands it <c>ContentRegistry.AlloyRecipes</c>):
/// <list type="bullet">
/// <item>what a vessel may take (<see cref="CanMix"/>): a plain kiln's crucible keeps to one metal, an alloy furnace (a
/// smeltery, <c>canAlloy</c>) takes any;</item>
/// <item>which metal the next melt chunk melts (<see cref="NextToMelt"/>): the lowest-id metal with pending charge;</item>
/// <item>alloying (<see cref="Resolve"/>): in a smeltery the molten metals that make a full set of an alloy become that
/// alloy, molten, the same ml in as out. When alloys compete for a metal they share, the one with the most full sets in
/// the vessel goes first (the first in the recipe list on a tie), so what the player put in decides; whatever makes no
/// full set stays as it is.</item>
/// </list>
/// </summary>
public static class AlloyRules
{
    /// <summary>Whether a vessel holding <paramref name="contents"/> may take a charge of <paramref name="materialId"/>:
    /// a smeltery (<paramref name="canAlloy"/>) always, a crucible when it is empty or holds only that metal. Capacity is
    /// the caller's check.</summary>
    public static bool CanMix(CrucibleComponent contents, byte materialId, bool canAlloy) =>
        canAlloy || contents.IsEmpty || (contents.Metals.Count == 1 && contents.Holds(materialId));

    /// <summary>The metal the next melt chunk melts, or 0 when nothing is pending: the lowest-id metal with pending
    /// charge.</summary>
    public static byte NextToMelt(CrucibleComponent contents)
    {
        foreach (var metal in contents.Metals)
            if (metal.PendingMl > 0) return metal.MaterialId;
        return 0;
    }

    /// <summary>How many full sets of <paramref name="alloy"/>'s parts the vessel's molten metal makes.</summary>
    public static int MoltenSets(CrucibleComponent contents, AlloyRecipe alloy)
    {
        var sets = int.MaxValue;
        foreach (var (part, ml) in alloy.Parts)
            sets = Math.Min(sets, contents.MoltenOf(part) / ml);
        return sets == int.MaxValue ? 0 : sets;
    }

    /// <summary>
    /// Turns the vessel's molten metal into alloys: repeatedly the alloy with the most full molten sets (the first in
    /// <paramref name="alloys"/> on a tie) takes every set it can, until no alloy makes a set. Each set's parts leave as
    /// molten ml and the same ml joins the result, molten. The total ml never changes, and nothing pending is touched.
    /// </summary>
    public static CrucibleComponent Resolve(CrucibleComponent contents, IReadOnlyList<AlloyRecipe> alloys)
    {
        while (true)
        {
            AlloyRecipe? best = null;
            var bestSets = 0;
            foreach (var alloy in alloys)
            {
                var sets = MoltenSets(contents, alloy);
                if (sets <= bestSets) continue;
                best = alloy;
                bestSets = sets;
            }
            if (best == null) return contents;
            foreach (var (part, ml) in best.Parts)
                contents = contents.With(part, -bestSets * ml, 0);
            contents = contents.With(best.ResultId, bestSets * best.SetMl, 0);
        }
    }
}
