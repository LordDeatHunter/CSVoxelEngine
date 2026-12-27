using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Recipes;

/// <summary>
/// One recipe a powered machine works (plans/TODO.md P-21): any of <see cref="InputIds"/>, <see cref="InputCount"/> of it a
/// unit, into <see cref="ResultCount"/> of <see cref="ResultId"/> and the <see cref="Byproducts"/>. Made from a machine's own
/// recipe folder (a stamp mill's <c>recipes/crush</c>, a sawmill's <c>recipes/saw</c>, a cutter's <c>recipes/cutter</c>) or from a crafting recipe
/// of one ingredient that the machine's tool would work by hand (the sawmill takes every <c>saw</c> recipe).
/// </summary>
public sealed record MachineRecipe(string Name, IReadOnlyList<ushort> InputIds, int InputCount, ushort ResultId,
    int ResultCount, IReadOnlyList<(ushort Id, int Count)> Byproducts)
{
    /// <summary>Every ingredient one craft takes, for a recipe of several (the assembler's); null for a one-stack recipe,
    /// whose input is <see cref="InputIds"/>.</summary>
    public IReadOnlyList<CraftingRecipe.Ingredient>? Ingredients { get; init; }

    /// <summary>A crafting recipe as a whole: every ingredient it takes, crafted from chests rather than held as a stack
    /// (it takes no stack, <see cref="InputIds"/> empty). The tool of the upgrade it names, if any, is worn in those chests
    /// like an ingredient (<see cref="Stations.StationUpgrade.WornIngredient"/>).</summary>
    public static MachineRecipe Whole(CraftingRecipe recipe) =>
        new(recipe.Name, [], 0, recipe.ResultId, recipe.ResultCount, [])
        {
            Ingredients = recipe.Upgrade is { } upgrade
                ? [.. recipe.Ingredients, upgrade.WornIngredient]
                : recipe.Ingredients,
        };

    /// <summary>The parts of a mix the machine holds side by side, each in a stack of its own, and how many of each a unit
    /// takes (black powder's saltpeter, sulfur and charcoal; the first is <see cref="InputIds"/>' one id); null for a
    /// one-stack recipe.</summary>
    public IReadOnlyList<(ushort Id, int Count)>? Mix { get; init; }

    /// <summary>Whether the recipe takes <paramref name="id"/>: as its input, or as a part of its mix.</summary>
    public bool Accepts(ushort id) => InputIds.Contains(id) || (Mix?.Any(p => p.Id == id) ?? false);

    /// <summary>Whether a machine holding the distinct <paramref name="ids"/> may work by this recipe: every one a part of
    /// its mix, or, for a one-stack recipe, a single id it takes.</summary>
    public bool TakesAll(IReadOnlyCollection<ushort> ids) =>
        Mix != null ? ids.All(Accepts) : ids.Count == 1 && InputIds.Contains(ids.First());

    /// <summary>How many of <paramref name="id"/> one unit takes (0 for an id the recipe does not take).</summary>
    public int Needs(ushort id) =>
        Mix != null ? Mix.FirstOrDefault(p => p.Id == id).Count : InputIds.Contains(id) ? InputCount : 0;

    /// <summary>A machine folder's recipe (the quern's schema): so many of one input a unit, or a crush recipe's mix.</summary>
    public static MachineRecipe From(CrushRecipe recipe) =>
        new(recipe.Name, [recipe.InputId], recipe.Ingredients[0].Count, recipe.ResultId, recipe.ResultCount, recipe.Byproducts)
        {
            Mix = recipe.Ingredients.Count > 1 ? recipe.Ingredients : null,
        };

    /// <summary>A crafting recipe of exactly one ingredient as a machine recipe, or null for one of several.</summary>
    public static MachineRecipe? From(CraftingRecipe recipe) =>
        recipe.Ingredients is [var only]
            ? new MachineRecipe(recipe.Name, only.AcceptedIds, only.Count, recipe.ResultId, recipe.ResultCount, [])
            : null;
}
