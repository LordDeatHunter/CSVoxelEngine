using System;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Turns an item's <c>throwBolt</c> object into a <see cref="ThrowBolt"/>, refusing the item (naming its file)
/// when a field is missing or out of range. Called by <see cref="ItemLoader"/>.</summary>
internal static class ThrowBoltParser
{
    internal static ThrowBolt? Parse(ItemDefinition definition, string path)
    {
        if (definition.ThrowBolt is not { } bolt) return null;
        if (definition.ThrowDamage == null || definition.ThrowChargeNeeded != null || definition.ThrowSpeedScale != null
            || definition.ThrowSticks)
            throw new InvalidOperationException(
                $"Item '{path}' has a throwBolt; it needs a throwDamage and takes no throwChargeNeeded, throwSpeedScale or throwSticks.");
        return new ThrowBolt(InRange(bolt.Speed, 1f, 100f, "speed", path), InRange(bolt.Gravity ?? 1f, 0f, 2f, "gravity", path),
            InRange(bolt.Seconds, 0.1f, 20f, "seconds", path), InRange(bolt.Cooldown, 0.1f, 10f, "cooldown", path));
    }

    private static float InRange(float? value, float min, float max, string field, string path) =>
        value is { } v && v >= min && v <= max
            ? v
            : throw new InvalidOperationException($"Item '{path}' has throwBolt.{field} {value}; expected {min}..{max}.");
}
