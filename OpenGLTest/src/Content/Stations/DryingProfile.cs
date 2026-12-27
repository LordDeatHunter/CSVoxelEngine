using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// How one kind of drying rack behaves, compiled from its block's <c>drying</c> object (<see cref="BlockType.Drying"/>):
/// what it dries and the pegs a thing hangs on, one thing a peg. The rules every rack shares live in
/// <see cref="Simulation.Drying.DryingRules"/>.
/// </summary>
/// <param name="Recipes">What it dries; never empty, no input twice.</param>
/// <param name="Pegs">Where each thing hangs, by facing and then by peg: the point its stem is tied to, in the cell (0..1).</param>
public sealed record DryingProfile(IReadOnlyList<DryingRecipe> Recipes, Vector3[][] Pegs)
{
    /// <summary>How many things hang on it at once.</summary>
    public int PegCount => Pegs[0].Length;

    /// <summary>What <paramref name="itemId"/> dries into, or null when the rack takes no such thing.</summary>
    public DryingRecipe? RecipeFor(ushort itemId) => Recipes.FirstOrDefault(r => r.InputId == itemId);
}
