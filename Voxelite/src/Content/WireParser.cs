using System;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Reads and validates an item's <c>wire</c> object into its <see cref="WireProfile"/>, each error naming the item
/// file.</summary>
internal static class WireParser
{
    private const float MaxFlow = 1_000_000f;

    /// <summary>The profile, or null for an item that is no wire to string.</summary>
    internal static WireProfile? Parse(ItemDefinition.WireDefinition? wire, string path)
    {
        if (wire == null) return null;
        if (!(wire.Flow > 0f && wire.Flow <= MaxFlow))
            throw new InvalidOperationException($"Item '{path}' has wire.flow {wire.Flow}; expected above 0 and at most {MaxFlow}.");
        if (string.IsNullOrEmpty(wire.Strand))
            throw new InvalidOperationException($"Item '{path}' has a wire without a strand texture.");
        return new WireProfile(wire.Flow, wire.Insulated, wire.Strand);
    }
}
