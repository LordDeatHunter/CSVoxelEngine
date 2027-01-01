using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Crafting;

/// <summary>What a click on a crafting row does.</summary>
public enum CraftPickState
{
    /// <summary>Nothing: something is missing.</summary>
    Missing,

    /// <summary>Makes the row's way.</summary>
    Ready,

    /// <summary>Opens the row, whose way the player has to pick.</summary>
    Ask,

    /// <summary>Gives the machine's ghost to set down: it is built in the world
    /// (<see cref="CraftingRecipe.BuiltAtSite"/>), whatever is on hand.</summary>
    Site,
}

/// <summary>
/// How a crafting row stands with the stock of the moment: the way it shows (and a click makes, when ready) and whether
/// there are others to open it for. A kept way (<see cref="CraftChoices"/>) is repeated while it can be made; once it
/// cannot, the row asks and never takes another by itself. With none kept, the only way there is needs no asking.
/// </summary>
/// <param name="Shown">The way the row shows. A member of 0 stands for a tag nothing on hand covers.</param>
/// <param name="Openable">Whether the row can be opened.</param>
/// <param name="Ways">How many ways the opened row offers.</param>
public readonly record struct CraftPick(CraftPickState State, CraftChoice Shown, bool Openable, int Ways)
{
    /// <summary>Reads <paramref name="row"/> against <paramref name="inventory"/>.</summary>
    public static CraftPick Of(Inventory inventory, CraftRow row)
    {
        if (row.Recipes.FirstOrDefault(r => r.BuiltAtSite) is { } site)
            return new CraftPick(CraftPickState.Site, Nearest(inventory, site), false, 1);
        var kept = inventory.CraftChoices.Of(row.ResultId);
        var options = row.Recipes.SelectMany(r => CraftOptions.Of(inventory, r)).ToArray();
        var ways = row.Recipes.Count > 1 ? row.Recipes.Count : options.Length;
        if (kept != null && inventory.CanCraftBatch(kept.Recipe, 1, kept.Pick))
            return new CraftPick(CraftPickState.Ready, kept, ways > 1, ways);
        if (options.Length == 0)
            return new CraftPick(CraftPickState.Missing, kept ?? Nearest(inventory, Closest(inventory, row)), ways > 1, ways);
        return kept == null && options.Length == 1
            ? new CraftPick(CraftPickState.Ready, options[0], ways > 1, ways)
            : new CraftPick(CraftPickState.Ask, options[0], true, ways);
    }

    // The recipe the stock comes closest to
    private static CraftingRecipe Closest(Inventory inventory, CraftRow row) => row.Recipes.MaxBy(r =>
        r.Ingredients.Count(i => CraftOptions.EnoughOf(inventory, i).Length > 0) / (float)r.Ingredients.Length)!;

    // The recipe with the most plentiful item for each of its ingredients
    private static CraftChoice Nearest(Inventory inventory, CraftingRecipe recipe) =>
        new(recipe, [.. recipe.Ingredients.Select(i => MostHeld(inventory, i))]);

    private static ushort MostHeld(Inventory inventory, CraftingRecipe.Ingredient ingredient)
    {
        if (!ingredient.HasAlternatives) return ingredient.AcceptedIds[0];
        var best = ingredient.AcceptedIds.MaxBy(id => InventoryCrafting.StockOf(inventory, ingredient, id));
        return InventoryCrafting.StockOf(inventory, ingredient, best) > 0 ? best : (ushort)0;
    }
}
