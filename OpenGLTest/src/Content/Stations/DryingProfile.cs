using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// How one kind of drying rack behaves, compiled from its block's <c>drying</c> object (<see cref="BlockType.Drying"/>):
/// what it dries and how that hangs. The rules every rack shares live in <see cref="Simulation.Drying.DryingRules"/> and
/// <see cref="Simulation.Drying.RackState"/>.
/// </summary>
/// <param name="Recipes">What it dries; never empty, no input twice.</param>
/// <param name="Hangs">How a load hangs, one entry for each <see cref="DryingRecipe.Fits"/> of the recipes, the fullest last.</param>
/// <param name="CrustId">The block the crumbs of catalyst on a piece are made of, 0 for none.</param>
public sealed record DryingProfile(IReadOnlyList<DryingRecipe> Recipes, IReadOnlyList<DryingHang> Hangs, ushort CrustId)
{
    /// <summary>The most pieces of anything that hang on it at once.</summary>
    public int PegCount => Hangs[^1].Count;

    /// <summary>What <paramref name="itemId"/> dries into, or null when the rack takes no such thing.</summary>
    public DryingRecipe? RecipeFor(ushort itemId) => Recipes.FirstOrDefault(r => r.InputId == itemId);

    /// <summary>How pieces hang of which <paramref name="fits"/> fit on the rack.</summary>
    public DryingHang HangFor(int fits) => Hangs.First(h => h.Count == fits);
}
