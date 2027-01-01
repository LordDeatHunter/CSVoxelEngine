using System;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Turns an item's <c>blade</c> object into a <see cref="BladeHold"/>, refusing the item (naming its file) when
/// the grip is not a texel of its sprite or the edge is not one of the three sides. Called by <see cref="ItemLoader"/>.</summary>
internal static class BladeParser
{
    /// <summary>The hold of <paramref name="blade"/>, or null when the item has none; the grip is measured against the
    /// sprite at <paramref name="texturePath"/>.</summary>
    internal static BladeHold? Parse(ItemDefinition.BladeDefinition? blade, string texturePath, string path)
    {
        if (blade == null) return null;
        var (width, height) = BowParser.SpriteSize(texturePath, path);
        var grip = BowParser.Texel(blade.Grip, width, height, "blade.grip", path);
        var edge = blade.Edge?.Trim().ToLowerInvariant() switch
        {
            null or "both" => 0,
            "right" => 1,
            "left" => -1,
            _ => throw new InvalidOperationException(
                $"Item '{path}' has blade.edge '{blade.Edge}'; expected left, right or both."),
        };
        return new BladeHold(grip, edge, blade.Flipped ?? false);
    }
}
