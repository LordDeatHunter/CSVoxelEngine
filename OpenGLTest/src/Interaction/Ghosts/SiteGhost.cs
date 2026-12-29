using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Interaction.Planning;

namespace VoxelEngine.Interaction.Ghosts;

/// <summary>
/// The big machine a player picked in the crafting list and has yet to set down, GL-free: it follows what they look at,
/// standing as the finished machine would (<see cref="PlacementPlanner"/>), until a right-click begins its building site
/// there or a left-click drops the idea. Local to one client: never saved, never sent, and it changes no block.
/// </summary>
public sealed class SiteGhost
{
    /// <summary>What is to be built, or null for none.</summary>
    public CraftingRecipe? Recipe { get; private set; }

    /// <summary>Where it would stand now, or null while the player looks at nothing it could stand against.</summary>
    public PlacementPlan? Plan { get; private set; }

    /// <summary>The cell and face looked at, which <see cref="Plan"/> goes against.</summary>
    internal (Vector3 Cell, Vector3 Normal) Against { get; private set; }

    /// <summary>Shows the machine <paramref name="recipe"/> builds.</summary>
    public void Show(CraftingRecipe recipe)
    {
        Cancel();
        Recipe = recipe;
    }

    /// <summary>Moves it to where it would stand against the face looked at.</summary>
    internal void Follow(PlacementPlan? plan, Vector3 cell, Vector3 normal)
    {
        Plan = plan;
        Against = (cell, normal);
    }

    /// <summary>A site was begun with it: a block that structures are built of stays in hand for the next one, anything
    /// else is done.</summary>
    internal void Placed()
    {
        if (Recipe is { } recipe && !BlockType.Types.Values.Any(t => t.Multiblock?.Materials.Any(m => m.Id == recipe.ResultId) == true)) Cancel();
    }

    /// <summary>Shows nothing any more.</summary>
    public void Cancel()
    {
        Recipe = null;
        Plan = null;
    }
}
