using System;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content.Blocks;

/// <summary>Parses a tree wood's <c>wood.tapHole</c> into a <see cref="TapHoleProfile"/>, refusing a bad field naming
/// the file. The tile and the liquid are resolved later, once the atlas and the molten materials exist.</summary>
internal static class TapHoleParser
{
    internal static TapHoleProfile? Parse(BlockDefinition definition, BlockRenderer renderer, string path)
    {
        if (definition.Wood?.TapHole is not { } hole) return null;
        if (renderer != BlockRenderer.TreeWood)
            throw new InvalidOperationException($"Block '{path}' has wood.tapHole but is no tree_wood block.");
        if (string.IsNullOrWhiteSpace(hole.Tile))
            throw new InvalidOperationException($"Block '{path}' has wood.tapHole with no tile.");
        if (string.IsNullOrWhiteSpace(hole.Liquid))
            throw new InvalidOperationException($"Block '{path}' has wood.tapHole with no liquid.");
        var thickness = hole.MinThickness ?? -1;
        if (thickness is < 0 or > 14)
            throw new InvalidOperationException(
                $"Block '{path}' has wood.tapHole.minThickness {hole.MinThickness}; expected a thin-wood thickness code 0..14.");
        var chance = hole.Chance ?? -1f;
        if (!float.IsFinite(chance) || chance is <= 0f or > 1f)
            throw new InvalidOperationException($"Block '{path}' has wood.tapHole.chance {hole.Chance}; expected above 0 up to 1.");
        var capacity = hole.CapacityMl ?? 0;
        if (capacity is < 1 or > 10000)
            throw new InvalidOperationException($"Block '{path}' has wood.tapHole.capacityMl {hole.CapacityMl}; expected 1..10000.");
        var refill = hole.RefillSeconds ?? 0f;
        if (!float.IsFinite(refill) || refill <= 0f)
            throw new InvalidOperationException($"Block '{path}' has wood.tapHole.refillSeconds {hole.RefillSeconds}; expected above 0.");
        return new TapHoleProfile
        {
            TileName = hole.Tile,
            MinThickness = thickness,
            Chance = chance,
            CapacityMl = capacity,
            RefillSeconds = refill,
            LiquidName = hole.Liquid,
        };
    }
}
