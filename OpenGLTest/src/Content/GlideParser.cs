using System;
using System.IO;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Turns a piece of gear's <c>equip.glide</c> object into a <see cref="GlideProfile"/>, refusing the item (naming
/// its file) when it is no accessory, a field is missing or out of range, or its model is no file. Called by
/// <see cref="ItemLoader.ParseEquip"/>.</summary>
internal static class GlideParser
{
    /// <summary>The profile of a piece worn in <paramref name="slot"/>, or null for one that does not glide.</summary>
    internal static GlideProfile? Parse(ItemDefinition.GlideDefinition? glide, GearSlot slot, string path)
    {
        if (glide == null) return null;
        if (slot != GearSlot.Accessory)
            throw new InvalidOperationException($"Item '{path}' has equip.glide but its slot is not accessory.");
        var speed = Within(glide.Speed, "speed", 4f, 40f, path);
        var sink = Within(glide.Sink, "sink", 0.5f, 10f, path);
        var diveSpeed = Within(glide.DiveSpeed, "diveSpeed", speed, 60f, path);
        var diveSink = Within(glide.DiveSink, "diveSink", sink, 40f, path);
        if (string.IsNullOrWhiteSpace(glide.Model) || !File.Exists(glide.Model))
            throw new InvalidOperationException($"Item '{path}' has equip.glide.model '{glide.Model}', which is no file.");
        return new GlideProfile(speed, sink, diveSpeed, diveSink, glide.Model);
    }

    private static float Within(float? value, string field, float min, float max, string path) =>
        value is { } number && number >= min && number <= max
            ? number
            : throw new InvalidOperationException($"Item '{path}' has equip.glide.{field} {value}; expected {min}..{max}.");
}
