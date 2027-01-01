using VoxelEngine.Content.Recipes;

namespace VoxelEngine.UI.Crafting;

/// <summary>One way to make an item: the recipe and, in its ingredients' order, the item each of them is made with.</summary>
public sealed record CraftChoice(CraftingRecipe Recipe, ushort[] Members)
{
    /// <summary>The member ingredient <paramref name="index"/> is made with, as the crafting rules ask for it.</summary>
    public ushort Pick(int index, CraftingRecipe.Ingredient ingredient) => Members[index];
}
