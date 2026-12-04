using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Turns an item's <c>rod</c> and <c>bait</c> objects into a <see cref="RodProfile"/> and a
/// <see cref="BaitProfile"/>, refusing the item (naming its file) when a field is missing or out of range. Called by
/// <see cref="ItemLoader"/>.</summary>
internal static class RodParser
{
    // A rod's line is drawn in model pixels: 16 to the block, as the held model is authored
    private const float PixelsPerBlock = 16f;

    /// <summary>
    /// The rod profile of <paramref name="rod"/>, or null when the item has none. A rod needs a held model, whose highest
    /// point is the tip its line leaves from, a positive cast speed and a line of a sane thickness.
    /// </summary>
    internal static RodProfile? Parse(ItemDefinition.RodDefinition? rod, HeldModel? model, string path)
    {
        if (rod == null) return null;
        if (model == null)
            throw new InvalidOperationException($"Item '{path}' has a rod but no heldModel for its line to leave from.");
        if (rod.CastSpeed is not { } speed || !(speed > 0f && speed <= 80f))
            throw new InvalidOperationException($"Item '{path}' has rod.castSpeed {rod.CastSpeed}; expected above 0 up to 80.");
        var line = rod.Line;
        var thickness = line?.Thickness ?? 0.4f;
        if (!(thickness > 0f && thickness <= 4f))
            throw new InvalidOperationException($"Item '{path}' has rod.line.thickness {thickness}; expected above 0 up to 4 pixels.");
        var color = BowParser.DefaultStringColor;
        if (line?.Color != null)
        {
            if (line.Color is not { Length: 3 } rgb || rgb.Any(c => c is < 0 or > 255))
                throw new InvalidOperationException($"Item '{path}' has a rod.line.color that is not three integers in 0..255.");
            color = new Rgba((byte)rgb[0], (byte)rgb[1], (byte)rgb[2]);
        }
        var tip = Vector3.Transform(new Vector3(0f, model.TipHeight, 0f), HeldModel.ToSpriteSpace);
        return new RodProfile(speed, tip, thickness / PixelsPerBlock, color);
    }

    /// <summary>The bait profile of <paramref name="bait"/>, or null when the item is no bait. Each factor defaults to 1
    /// and must lie in 0.5..4.</summary>
    internal static BaitProfile? ParseBait(ItemDefinition.BaitDefinition? bait, string path)
    {
        if (bait == null) return null;
        return new BaitProfile(Factor(bait.Range, "bait.range", path), Factor(bait.Bite, "bait.bite", path));
    }

    private static float Factor(float? value, string field, string path)
    {
        var v = value ?? 1f;
        if (!(v >= 0.5f && v <= 4f))
            throw new InvalidOperationException($"Item '{path}' has {field} {value}; expected 0.5..4.");
        return v;
    }
}
