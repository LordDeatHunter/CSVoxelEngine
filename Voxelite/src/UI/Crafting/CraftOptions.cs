using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Crafting;

/// <summary>
/// Which ways to make something an inventory allows right now, GL-free. A way is a recipe with one item picked for every
/// ingredient, and it counts only when that item alone covers its ingredient, the station is near and the result fits.
/// The crafting list asks it whether there is anything to choose, and both sides of a connection ask it whether a craft
/// was a choice worth keeping (<see cref="Inventory.Craft"/>).
/// </summary>
public static class CraftOptions
{
    /// <summary>The most crafts one click or one intent makes: more than any tab's room takes.</summary>
    public const int MaxBatch = Inventory.BlockCapacity;

    /// <summary>Every way <paramref name="recipe"/> can be made now, found as they are asked for.</summary>
    public static IEnumerable<CraftChoice> Of(Inventory inventory, CraftingRecipe recipe)
    {
        if (!InventoryCrafting.HasStation(inventory, recipe)) yield break;
        var enough = new ushort[recipe.Ingredients.Length][];
        for (var i = 0; i < enough.Length; i++)
        {
            enough[i] = EnoughOf(inventory, recipe.Ingredients[i]);
            if (enough[i].Length == 0) yield break;
        }

        // Counts through the picks like an odometer, the last ingredient fastest
        var at = new int[enough.Length];
        while (true)
        {
            var choice = new CraftChoice(recipe, [.. at.Select((pick, i) => enough[i][pick])]);
            if (inventory.CanCraftBatch(recipe, 1, choice.Pick)) yield return choice;
            var wheel = at.Length - 1;
            while (wheel >= 0 && ++at[wheel] == enough[wheel].Length) at[wheel--] = 0;
            if (wheel < 0) yield break;
        }
    }

    /// <summary>The items <paramref name="ingredient"/> accepts that alone cover one craft of it.</summary>
    public static ushort[] EnoughOf(Inventory inventory, CraftingRecipe.Ingredient ingredient) =>
        [.. ingredient.AcceptedIds.Where(id => InventoryCrafting.StockOf(inventory, ingredient, id) >= ingredient.Units)];

    /// <summary>Whether every ingredient of one craft is on hand, wherever its station is and whether the result fits or
    /// not.</summary>
    public static bool HasMaterials(Inventory inventory, CraftingRecipe recipe) =>
        Array.TrueForAll(recipe.Ingredients, i => EnoughOf(inventory, i).Length > 0);

    /// <summary>Whether anything <paramref name="recipe"/> uses is on hand.</summary>
    public static bool HoldsAny(Inventory inventory, CraftingRecipe recipe) =>
        Array.Exists(recipe.Ingredients, i => InventoryCrafting.AvailableFor(inventory, i) > 0);

    /// <summary>Whether <paramref name="resultId"/> can be made in more than one way now.</summary>
    public static bool IsChoice(Inventory inventory, ushort resultId) =>
        ContentRegistry.CraftingRecipes.Where(r => r.ResultId == resultId)
            .SelectMany(r => Of(inventory, r)).Skip(1).Any();

    /// <summary>Whether <paramref name="recipe"/> can be made now with item <paramref name="id"/> for ingredient
    /// <paramref name="index"/>.</summary>
    public static bool CanUse(Inventory inventory, CraftingRecipe recipe, int index, ushort id) =>
        Of(inventory, recipe).Any(choice => choice.Members[index] == id);

    /// <summary>How many crafts of <paramref name="choice"/> the stock, the station's tool and the room allow, up to
    /// <see cref="MaxBatch"/>.</summary>
    public static int Most(Inventory inventory, CraftChoice choice)
    {
        var recipe = choice.Recipe;
        var most = Math.Min(MaxBatch, inventory.NearTools.UsesLeft(recipe));
        for (var i = 0; i < recipe.Ingredients.Length; i++)
            most = Math.Min(most, InventoryCrafting.StockOf(inventory, recipe.Ingredients[i], choice.Members[i])
                                  / Math.Max(1, recipe.Ingredients[i].Units));
        if (most < 1 || inventory.CanCraftBatch(recipe, most, choice.Pick)) return Math.Max(0, most);

        // The room runs out first: the largest batch that still fits
        var (fits, tooMany) = (0, most);
        while (tooMany - fits > 1)
        {
            var half = (fits + tooMany) / 2;
            if (inventory.CanCraftBatch(recipe, half, choice.Pick)) fits = half;
            else tooMany = half;
        }
        return fits;
    }
}
