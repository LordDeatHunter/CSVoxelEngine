using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// How many mined ore chunks an item costs, by ore, walked back through the shipped recipes: crafting, the anvil, the
/// quench (an anvil recipe's second input too), the smeltery's carburizer, the bloomery, casting (molten metal by the ml, an alloy by its parts), the
/// spring coiler (its wire cut by hand, as a player without a cutter must) and the quern, with the steps the chain takes. A raw ore is any quern input; anything that comes from no ore (wood, leather,
/// coke) costs nothing. A test fixture for the pacing relations (PR-13).
/// </summary>
public sealed class RawOreCost
{
    /// <summary>An item's cost: ore chunks by ore id, their sum, and the processing steps on the way.</summary>
    public sealed record Cost(IReadOnlyDictionary<ushort, double> ByOre, IReadOnlySet<string> Steps)
    {
        public double Total => ByOre.Values.Sum();

        public static readonly Cost None = new(new Dictionary<ushort, double>(), new HashSet<string>());

        public Cost Times(double factor) => new(ByOre.ToDictionary(kv => kv.Key, kv => kv.Value * factor), Steps);

        public Cost Plus(Cost other)
        {
            var sum = new Dictionary<ushort, double>(ByOre);
            foreach (var (ore, amount) in other.ByOre) sum[ore] = sum.GetValueOrDefault(ore) + amount;
            return new Cost(sum, Steps.Union(other.Steps).ToHashSet());
        }

        public Cost Via(string step) => new(ByOre, Steps.Append(step).ToHashSet());
    }

    private readonly Dictionary<ushort, Cost> _items = [];
    private readonly HashSet<ushort> _walking = [];

    /// <summary>The cost of one <paramref name="id"/>.</summary>
    public Cost Of(ushort id)
    {
        if (_items.TryGetValue(id, out var known)) return known;
        if (!_walking.Add(id)) return Cost.None;
        var cost = Walk(id);
        _walking.Remove(id);
        _items[id] = cost;
        return cost;
    }

    /// <summary>The summed cost of the named items, skipping a name no item has.</summary>
    public Cost OfAll(IEnumerable<string> names) =>
        names.Aggregate(Cost.None, (sum, name) => ContentRegistry.TryResolveItem(name, out var id) ? sum.Plus(Of(id)) : sum);

    /// <summary>The quern recipes that grind a raw ore: an item input (an ore chunk). A block input (stone into its
    /// pebbles, cobblestone into gravel) is building stone, not ore, and neither is an input ground into something
    /// water wets (grain into flour, which becomes dough) or a mix only a machine stamps (black powder).</summary>
    internal static IEnumerable<CrushRecipe> OreCrushes =>
        ContentRegistry.CrushRecipes.Where(r => ItemRegistry.IsItem(r.InputId) && !r.MachineOnly
                                                && ContentRegistry.QuenchRecipeForInput(r.ResultId) == null);

    private Cost Walk(ushort id)
    {
        if (OreCrushes.Any(r => r.InputId == id))
            return new Cost(new Dictionary<ushort, double> { [id] = 1 }, new HashSet<string>());
        if (OreCrushes.FirstOrDefault(r => r.ResultId == id) is { } crush)
            return Of(crush.InputId).Times(1.0 / crush.ResultCount).Via("quern");
        if (ContentRegistry.WorkRecipeForResult(id) is { } work)
            return Of(work.InputId).Times((double)work.InputCount / work.ResultCount)
                .Plus(work.ExtraId == 0 ? Cost.None : Of(work.ExtraId).Times((double)work.ExtraCount / work.ResultCount))
                .Via(work.Station);
        foreach (var type in BlockType.Types.Values)
        {
            if (type.Kiln?.Carburize is { } carburize && carburize.ResultId == id)
                return Of(carburize.InputId).Via("carburize");
            if (type.Bloomery is { } bloomery && bloomery.BloomId == id) return Of(bloomery.OreId).Via("bloomery");
        }
        if (ContentRegistry.CastRecipesList.FirstOrDefault(r => r.ResultId == id) is { } cast)
            return PerMl(cast.MaterialId).Times((double)cast.AmountMl / cast.ResultCount).Via("cast");
        if (ContentRegistry.RecipeForResult(id) is not { } recipe)
            return ContentRegistry.CoilRecipes.FirstOrDefault(r => r.ResultId == id) is { } coil
                ? Of(coil.InputId).Times((double)coil.Ingredients[0].Count / coil.ResultCount).Via("coil")
                : Cost.None;
        var total = Cost.None;
        // A bench's wirecutter wears like an ingredient of the wire it cuts
        var spent = recipe.Upgrade is { Assembler: true } cutter ? recipe.Ingredients.Append(cutter.WornIngredient) : recipe.Ingredients;
        foreach (var ingredient in spent)
        {
            // A tool the recipe only wears costs the share of it one craft wears off
            var (cheapest, takes) = ingredient.AcceptedIds
                .Select(i => (Cost: Of(i), Takes: ingredient.IsTool
                    ? (double)ingredient.Wear / ItemRegistry.TryGet(i)!.MaxDurability : ingredient.Count))
                .MinBy(c => c.Cost.Total * c.Takes);
            total = total.Plus(cheapest.Times(takes));
        }
        return total.Times(1.0 / recipe.ResultCount).Via("craft");
    }

    /// <summary>The cost of one ml of a molten metal: an alloy by its parts, a pure metal by the crushed ore it melts
    /// from.</summary>
    private Cost PerMl(byte material)
    {
        if (ContentRegistry.AlloyRecipes.FirstOrDefault(r => r.ResultId == material) is { } alloy)
            return alloy.Parts.Aggregate(Cost.None, (sum, part) => sum.Plus(PerMl(part.MaterialId).Times(part.Ml)))
                .Times(1.0 / alloy.SetMl).Via("alloy");
        var melt = ContentRegistry.MeltRecipes.FirstOrDefault(r =>
            r.MaterialId == material && OreCrushes.Any(c => c.ResultId == r.InputId));
        return melt == null ? Cost.None : Of(melt.InputId).Times(1.0 / melt.AmountMl);
    }
}
