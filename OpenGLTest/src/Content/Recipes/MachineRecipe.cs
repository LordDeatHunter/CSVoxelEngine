using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Recipes;

/// <summary>
/// One recipe a powered machine works (plans/TODO.md P-21): any of <see cref="InputIds"/>, <see cref="InputCount"/> of it a
/// unit, into <see cref="ResultCount"/> of <see cref="ResultId"/> and the <see cref="Byproducts"/>. Made from a machine's own
/// recipe folder (a stamp mill's <c>recipes/crush</c>, a sawmill's <c>recipes/saw</c>, one input a unit) or from a crafting recipe
/// of one ingredient that the machine's tool would work by hand (the sawmill takes every <c>saw</c> recipe).
/// </summary>
public sealed record MachineRecipe(string Name, IReadOnlyList<ushort> InputIds, int InputCount, ushort ResultId,
    int ResultCount, IReadOnlyList<(ushort Id, int Count)> Byproducts)
{
    /// <summary>Every ingredient one craft takes, for a recipe of several (the assembler's); null for a one-stack recipe,
    /// whose input is <see cref="InputIds"/>.</summary>
    public IReadOnlyList<CraftingRecipe.Ingredient>? Ingredients { get; init; }

    /// <summary>A crafting recipe as a whole: every ingredient it takes, crafted from chests rather than held as a stack
    /// (it takes no stack, <see cref="InputIds"/> empty).</summary>
    public static MachineRecipe Whole(CraftingRecipe recipe) =>
        new(recipe.Name, [], 0, recipe.ResultId, recipe.ResultCount, []) { Ingredients = recipe.Ingredients };

    /// <summary>Whether the recipe takes <paramref name="id"/>.</summary>
    public bool Accepts(ushort id) => InputIds.Contains(id);

    /// <summary>A machine folder's recipe (the quern's schema): one input a unit.</summary>
    public static MachineRecipe From(CrushRecipe recipe) =>
        new(recipe.Name, [recipe.InputId], 1, recipe.ResultId, recipe.ResultCount, recipe.Byproducts);

    /// <summary>A crafting recipe of exactly one ingredient as a machine recipe, or null for one of several.</summary>
    public static MachineRecipe? From(CraftingRecipe recipe) =>
        recipe.Ingredients is [var only]
            ? new MachineRecipe(recipe.Name, only.AcceptedIds, only.Count, recipe.ResultId, recipe.ResultCount, [])
            : null;
}
