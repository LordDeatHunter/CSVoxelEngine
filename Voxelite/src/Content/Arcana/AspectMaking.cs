using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// One recipe of any station, flattened for <see cref="RecipeAspects"/>: what it consumes and what it gives, over nodes
/// that are block or item ids (below <see cref="MaterialBase"/>) or molten materials (<see cref="MaterialBase"/> plus
/// the material id, counted in milliliters), so a melt then a cast derive like one recipe.
/// </summary>
/// <param name="Name">The recipe's file name, for a test's message.</param>
/// <param name="Inputs">What one run consumes.</param>
/// <param name="Outputs">What one run gives: a node and its count.</param>
public sealed record AspectMaking(string Name, IReadOnlyList<AspectMaking.Input> Inputs,
    IReadOnlyList<(int Node, double Count)> Outputs)
{
    /// <summary>The first node of the molten-material range.</summary>
    public const int MaterialBase = 1 << 16;

    /// <summary>One consumed input: any of <paramref name="Nodes"/> (a tag offers several), <paramref name="Count"/> of it.</summary>
    public sealed record Input(int[] Nodes, double Count);
}
