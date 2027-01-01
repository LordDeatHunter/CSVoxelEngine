using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// How one kind of drying rack behaves, compiled from its block's <c>drying</c> object (<see cref="BlockType.Drying"/>):
/// how much it bears and how that hangs. What dries is the same on every rack (<see cref="DryingRecipe"/>); the rules they
/// share live in <see cref="Simulation.Drying.DryingRules"/> and <see cref="Simulation.Drying.RackState"/>.
/// </summary>
/// <param name="Capacity">The most weight that hangs on it at once.</param>
/// <param name="Hangs">How a load hangs, one entry for each number of pieces that fills the rack, the fullest last.</param>
/// <param name="CrustId">The block the crumbs of catalyst on a piece are made of, 0 for none.</param>
public sealed record DryingProfile(int Capacity, IReadOnlyList<DryingHang> Hangs, ushort CrustId)
{
    /// <summary>What it dries: every drying recipe light enough for it, no input twice. Set once the recipes are loaded.</summary>
    public IReadOnlyList<DryingRecipe> Recipes { get; internal set; } = [];

    /// <summary>The most pieces of anything that hang on it at once.</summary>
    public int PegCount => Hangs[^1].Count;

    /// <summary>What <paramref name="itemId"/> dries into, or null when the rack takes no such thing.</summary>
    public DryingRecipe? RecipeFor(ushort itemId) => Recipes.FirstOrDefault(r => r.InputId == itemId);

    /// <summary>How many of the recipe's input the rack holds.</summary>
    public int FitsOf(DryingRecipe recipe) => Capacity / recipe.Weight;

    /// <summary>How pieces hang of which <paramref name="fits"/> fit on the rack.</summary>
    public DryingHang HangFor(int fits) => Hangs.First(h => h.Count == fits);
}
