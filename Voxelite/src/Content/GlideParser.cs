using System;
using System.IO;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Content;

/// <summary>Turns a piece of gear's <c>equip.glide</c> object into a <see cref="GlideProfile"/>, refusing the item (naming
/// its file) when the object and the slot disagree, a field is missing or out of range, or its model is no file. Called by
/// <see cref="ItemLoader.ParseEquip"/>.</summary>
internal static class GlideParser
{
    /// <summary>The profile of a piece worn in <paramref name="slot"/>: required in the glider slot, refused elsewhere.</summary>
    internal static GlideProfile? Parse(ItemDefinition.GlideDefinition? glide, GearSlot slot, string path)
    {
        if (slot != GearSlot.Glider)
        {
            if (glide != null)
                throw new InvalidOperationException($"Item '{path}' has equip.glide but its slot is not glider.");
            return null;
        }
        if (glide == null)
            throw new InvalidOperationException($"Item '{path}' is worn in the glider slot but has no equip.glide.");
        if (string.IsNullOrWhiteSpace(glide.Model) || !File.Exists(glide.Model))
            throw new InvalidOperationException($"Item '{path}' has equip.glide.model '{glide.Model}', which is no file.");
        var sink = Within(glide.Sink, "sink", 0.5f, 10f, path);
        if (IsParachute(glide.Mode, path))
        {
            if (glide.DiveSpeed != null || glide.DiveSink != null)
                throw new InvalidOperationException($"Item '{path}' has an equip.glide dive, but a parachute never dives.");
            // Steered no faster than a run, which is what the server lets a body move
            var steer = Within(glide.Speed, "speed", 0f, PlayerPhysics.BaseSpeed * PlayerPhysics.SprintMultiplier, path);
            return new GlideProfile(steer, sink, steer, sink, glide.Model, Parachute: true);
        }
        var speed = Within(glide.Speed, "speed", 4f, 40f, path);
        var diveSpeed = Within(glide.DiveSpeed, "diveSpeed", speed, 60f, path);
        var diveSink = Within(glide.DiveSink, "diveSink", sink, 40f, path);
        return new GlideProfile(speed, sink, diveSpeed, diveSink, glide.Model);
    }

    private static bool IsParachute(string? mode, string path) => mode switch
    {
        null or "glide" => false,
        "parachute" => true,
        _ => throw new InvalidOperationException($"Item '{path}' has equip.glide.mode '{mode}'; expected glide or parachute."),
    };

    private static float Within(float? value, string field, float min, float max, string path) =>
        value is { } number && number >= min && number <= max
            ? number
            : throw new InvalidOperationException($"Item '{path}' has equip.glide.{field} {value}; expected {min}..{max}.");
}
