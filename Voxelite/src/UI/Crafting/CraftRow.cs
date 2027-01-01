using System.Collections.Generic;
using VoxelEngine.Content.Recipes;

namespace VoxelEngine.UI.Crafting;

/// <summary>One item of the crafting list.</summary>
/// <param name="ResultId">The item it makes.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Recipes">The recipes for it the list may show.</param>
/// <param name="Ready">Whether it stands under CAN MAKE NOW; the list holds that for a moment after a craft, so ask
/// <see cref="CraftPick"/> what a click does.</param>
public sealed record CraftRow(ushort ResultId, string Name, IReadOnlyList<CraftingRecipe> Recipes, bool Ready);
