using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// Every loaded recipe of every station as an <see cref="AspectMaking"/>, in load order: crafting, assembling, cooking, baking,
/// crushing, quenching, sawing, washing, coiling, cutting, spinning, weaving, the work stations, melting, casting and alloying. Read once at load by
/// <see cref="ArcanaSourceLoader"/>; the no-gain test walks the same list.
/// </summary>
internal static class RecipeMakings
{
    internal static List<AspectMaking> All()
    {
        var list = new List<AspectMaking>();
        foreach (var r in ContentRegistry.Recipes.Concat(ContentRegistry.AssemblyRecipes))
            list.Add(new AspectMaking(r.Name,
                r.Ingredients.Where(i => !i.IsTool)
                    .Select(i => new AspectMaking.Input(i.AcceptedIds.Select(id => (int)id).ToArray(), i.Count))
                    .ToList(),
                [(r.ResultId, r.ResultCount)]));
        foreach (var r in ContentRegistry.CookRecipes.Concat(ContentRegistry.BakeRecipes))
            list.Add(Single(r.Name, r.InputId, 1, [(r.ResultId, r.ResultCount)]));
        foreach (var r in ContentRegistry.DryBurnRecipes)
            list.Add(Single(r.Name, r.InputId, r.InputCount, [(r.ResultId, r.ResultCount)]));
        foreach (var r in ContentRegistry.CrushRecipes.Concat(ContentRegistry.QuenchRecipes)
                     .Concat(ContentRegistry.MachineOnlyRecipes).Concat(ContentRegistry.SpinRecipes)
                     .Concat(ContentRegistry.WeaveRecipes))
            list.Add(new AspectMaking(r.Name,
                r.Ingredients.Select(i => new AspectMaking.Input([i.Id], i.Count)).ToList(),
                r.Outputs.Select(o => ((int)o.Id, (double)o.Count)).ToList()));
        foreach (var r in ContentRegistry.WorkRecipesList)
        {
            var outputs = new List<(int, double)> { (r.ResultId, r.ResultCount) };
            if (r.ByproductId != 0 && r.ByproductCount > 0) outputs.Add((r.ByproductId, r.ByproductCount));
            list.Add(Single(r.Name, r.InputId, r.InputCount, outputs));
        }
        // A salvaged item only gives back the metal it was made from, which is no making of that metal
        foreach (var r in ContentRegistry.MeltRecipes.Where(r => !r.Salvage))
            list.Add(Single(r.Name, r.InputId, 1, [(Material(r.MaterialId), r.AmountMl)]));
        foreach (var r in ContentRegistry.CastRecipes)
            list.Add(new AspectMaking(r.Name, [new AspectMaking.Input([Material(r.MaterialId)], r.AmountMl)],
                [(r.ResultId, r.ResultCount)]));
        foreach (var r in ContentRegistry.AlloyRecipesList)
            list.Add(new AspectMaking(r.Name,
                r.Parts.Select(p => new AspectMaking.Input([Material(p.MaterialId)], p.Ml)).ToList(),
                [(Material(r.ResultId), r.Parts.Sum(p => p.Ml))]));
        return list;
    }

    private static int Material(byte id) => AspectMaking.MaterialBase + id;

    private static AspectMaking Single(string name, ushort input, int count, List<(int, double)> outputs) =>
        new(name, [new AspectMaking.Input([input], count)], outputs);
}
