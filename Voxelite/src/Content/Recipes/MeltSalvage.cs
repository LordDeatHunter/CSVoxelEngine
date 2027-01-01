using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Items;

namespace VoxelEngine.Content.Recipes;

/// <summary>
/// The melt recipes nobody writes: every item crafted or worked from a molten metal's forms (a tool from its cast head,
/// a plate from an ingot, armor from chain, a machine's wire and springs) melts back into exactly the metal its recipe took, worn or not, and its wood
/// and leather burn away. An item made several ways gives the least of them, so no detour through another recipe gains
/// metal; one that mixes two materials, or can be made without any, does not melt. Placed blocks stay out of it. Runs
/// once every recipe is loaded.
/// </summary>
internal sealed class MeltSalvage
{
    // The metal one unit gives: material 0 when it gives none
    private readonly record struct Metal(byte MaterialId, int Ml);

    private readonly Dictionary<ushort, Metal> _known = [];
    private readonly HashSet<ushort> _walking = [];

    /// <summary>Adds a <see cref="MeltRecipe.Salvage"/> recipe for every item that has metal in it and no
    /// <c>recipes/melt</c> file.</summary>
    internal static void AddRecipes()
    {
        var salvage = new MeltSalvage();
        var made = new List<MeltRecipe>();
        foreach (var item in ItemRegistry.All)
            if (ItemRegistry.IsItem(item.Id) && ContentRegistry.MeltRecipeForInput(item.Id) == null
                && salvage.Of(item.Id) is { MaterialId: not 0 } metal)
                made.Add(new MeltRecipe(item.SourceName, item.Id, metal.MaterialId, metal.Ml, salvage: true));
        ContentRegistry.MeltRecipes.AddRange(made);
    }

    private Metal Of(ushort id)
    {
        if (ContentRegistry.MeltRecipeForInput(id) is { } melt) return new Metal(melt.MaterialId, melt.AmountMl);
        if (_known.TryGetValue(id, out var known)) return known;
        // A recipe that leads back to the item itself (packing and unpacking) says nothing about its metal
        if (!_walking.Add(id)) return default;
        var metal = LeastOfItsMakings(id);
        _walking.Remove(id);
        _known[id] = metal;
        return metal;
    }

    private Metal LeastOfItsMakings(ushort id)
    {
        Metal? least = null;
        foreach (var recipe in ContentRegistry.Recipes)
        {
            if (recipe.ResultId != id) continue;
            var parts = new List<(Metal, int)>();
            foreach (var ingredient in recipe.Ingredients.Where(i => !i.IsTool))
                parts.Add((LeastOf(ingredient.AcceptedIds), ingredient.Count));
            least = Lesser(least, PerUnit(parts, recipe.ResultCount));
        }
        foreach (var recipe in ContentRegistry.WorkRecipesList)
        {
            if (recipe.ResultId != id) continue;
            var parts = new List<(Metal, int)> { (Of(recipe.InputId), recipe.InputCount) };
            if (recipe.ExtraId != 0) parts.Add((Of(recipe.ExtraId), recipe.ExtraCount));
            least = Lesser(least, PerUnit(parts, recipe.ResultCount));
        }
        foreach (var recipe in ContentRegistry.MachineOnlyRecipes)
            if (recipe.ResultId == id)
                least = Lesser(least, PerUnit(
                    recipe.Ingredients.Select(i => (Of(i.Id), i.Count)).ToList(), recipe.ResultCount));
        return least ?? default;
    }

    // What an ingredient that takes any of several items is sure to have put in
    private Metal LeastOf(ushort[] ids)
    {
        Metal? least = null;
        foreach (var id in ids)
            least = Lesser(least, Of(id));
        return least ?? default;
    }

    private static Metal Lesser(Metal? a, Metal b)
    {
        if (a is not { } first) return b;
        if (first.MaterialId != b.MaterialId) return default;
        return first.Ml <= b.Ml ? first : b;
    }

    // The metal of one result: the parts' own, summed and shared out, or none when they are of two materials
    private static Metal PerUnit(List<(Metal Metal, int Count)> parts, int resultCount)
    {
        byte material = 0;
        var ml = 0;
        foreach (var (metal, count) in parts)
        {
            if (metal.MaterialId == 0) continue;
            if (material != 0 && material != metal.MaterialId) return default;
            material = metal.MaterialId;
            ml += metal.Ml * count;
        }
        ml /= Math.Max(1, resultCount);
        return ml > 0 ? new Metal(material, ml) : default;
    }
}
