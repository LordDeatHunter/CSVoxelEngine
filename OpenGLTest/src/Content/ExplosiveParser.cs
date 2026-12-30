using System;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content;

/// <summary>Turns the <c>explosive</c> object of a block or an item into an <see cref="ExplosiveProfile"/>, refusing the
/// file by name when a field is missing or out of range.</summary>
internal static class ExplosiveParser
{
    /// <summary>A block's. It burns as itself, so it names no sprite, and a fluid cannot be one.</summary>
    internal static ExplosiveProfile? ParseBlock(BlockDefinition definition, string path)
    {
        if (definition.Explosive is not { } explosive) return null;
        if (explosive.LitTexture != null)
            throw new InvalidOperationException($"Block '{path}' has explosive.litTexture; only an item has one.");
        if (definition.Fluid ?? false)
            throw new InvalidOperationException($"Block '{path}' is a fluid and cannot be explosive.");
        return Parse(explosive, $"Block '{path}'");
    }

    /// <summary>An item's. Throwing it lights it, so it must be a throwable that is wound up and leaves the hand whole.</summary>
    internal static ExplosiveProfile? ParseItem(ItemDefinition definition, string path)
    {
        if (definition.Explosive is not { } explosive) return null;
        if (definition.ThrowDamage == null || definition.ThrowBolt != null || definition.ThrowSticks
            || definition.ThrowBlock != null || definition.ThrowModel != null)
            throw new InvalidOperationException(
                $"Item '{path}' is explosive; it needs a throwDamage and takes no throwBolt, throwSticks, throwBlock or throwModel.");
        if (string.IsNullOrWhiteSpace(explosive.LitTexture))
            throw new InvalidOperationException($"Item '{path}' is explosive but names no explosive.litTexture.");
        return Parse(explosive, $"Item '{path}'") with { LitTexture = explosive.LitTexture };
    }

    private static ExplosiveProfile Parse(ExplosiveDefinition explosive, string owner) =>
        new(InRange(explosive.Radius, 0.5f, ExplosionConfig.MaxRadius, "radius", owner),
            (int)InRange(explosive.Damage, 0f, 1000f, "damage", owner),
            InRange(explosive.Fuse, 0.05f, 60f, "fuse", owner));

    private static float InRange(float? value, float min, float max, string field, string owner) =>
        value is { } v && v >= min && v <= max
            ? v
            : throw new InvalidOperationException($"{owner} has explosive.{field} {value}; expected {min}..{max}.");
}
