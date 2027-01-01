using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Steps;

/// <summary>
/// One way to get something: a recipe of any station, or a place in the world it comes from (no <paramref name="Inputs"/>).
/// Things are nodes, as in <see cref="AspectMaking"/>: a block or item id, or a molten material counted in milliliters. A
/// metal piece is its cold form.
/// </summary>
/// <param name="Inputs">What one run takes; a tool it only wears is told in <paramref name="Where"/> instead.</param>
/// <param name="Outputs">What one run gives.</param>
/// <param name="Verb">What the player does, put before the amount and the name ("Pour", "Crush into"); empty for a
/// gathered thing.</param>
/// <param name="Where">Where and with what, in a few words.</param>
/// <param name="IconId">The station's block or item, 0 to show the thing itself.</param>
public sealed record StepWay(StepKind Kind, IReadOnlyList<StepWay.Input> Inputs, IReadOnlyList<(int Node, int Count)> Outputs,
    string Verb, string Where, ushort IconId)
{
    /// <summary>One thing a run takes: any of <paramref name="Nodes"/>, <paramref name="Count"/> of it.</summary>
    public sealed record Input(int[] Nodes, int Count);

    /// <summary>The crafting recipe this is, or null.</summary>
    public CraftingRecipe? Recipe { get; init; }

    /// <summary>Whether it brings a thing in from the world rather than making it.</summary>
    public bool IsRaw => Inputs.Count == 0;

    /// <summary>How many of <paramref name="node"/> one run gives.</summary>
    public int Gives(int node)
    {
        foreach (var output in Outputs)
            if (output.Node == node) return output.Count;
        return 0;
    }

    /// <summary>Whether <paramref name="node"/> is a molten material.</summary>
    public static bool IsMolten(int node) => node >= AspectMaking.MaterialBase;

    /// <summary>"8 Malachite", "200 ml Bronze".</summary>
    public static string Amount(int node, int count) => IsMolten(node) ? $"{count} ml {NameOf(node)}" : $"{count} {NameOf(node)}";

    /// <summary>The display name of <paramref name="node"/>.</summary>
    public static string NameOf(int node) => IsMolten(node)
        ? ContentRegistry.MoltenMaterialById((byte)(node - AspectMaking.MaterialBase))!.MetalName
        : Inventory.DisplayName((ushort)node);
}
