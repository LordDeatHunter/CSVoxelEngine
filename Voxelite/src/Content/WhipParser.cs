using System;
using System.IO;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Whips;

namespace VoxelEngine.Content;

/// <summary>Turns an item's <c>whip</c> object into a <see cref="WhipProfile"/>, refusing the item (naming its file) when a
/// field is missing or out of range. Called by <see cref="ItemLoader"/>.</summary>
internal static class WhipParser
{
    /// <summary>The whip profile of <paramref name="item"/>, or null when it is none. A <c>whip</c> attack and a <c>whip</c>
    /// object come together, and need a held model for the handle, whose tip the lash leaves from.</summary>
    internal static WhipProfile? Parse(ItemDefinition item, AttackPattern attack, string path)
    {
        if (item.Whip is not { } whip)
            return attack == AttackPattern.Whip
                ? throw new InvalidOperationException($"Item '{path}' has attack whip but no whip object.")
                : null;
        if (attack != AttackPattern.Whip)
            throw new InvalidOperationException($"Item '{path}' has a whip object, which needs attack whip.");
        if (item.EntityDamage != null)
            throw new InvalidOperationException($"Item '{path}' sets entityDamage beside whip.damage, which is its damage.");
        if (string.IsNullOrWhiteSpace(item.HeldModel))
            throw new InvalidOperationException($"Item '{path}' has a whip but no heldModel for its handle.");

        var windup = In(whip.WindupSeconds ?? WhipConfig.DefaultWindupSeconds, 0.1f, 10f, "windupSeconds", path);
        var thickness = In(whip.Thickness, 0.01f, 0.5f, "thickness", path);
        var tip = whip.TipModel == null ? null : Model(whip.TipModel, "tipModel", path);
        return new WhipProfile(
            In(whip.Range, WhipConfig.MinRange, WhipConfig.MaxRange, "range", path),
            In(whip.Damage, 1f, 1000f, "damage", path),
            windup,
            In(whip.FullSeconds ?? WhipConfig.DefaultFullSeconds, windup + 0.05f, 20f, "fullSeconds", path),
            (int)In(whip.Segments, 8f, WhipConfig.MaxSegments, "segments", path),
            thickness,
            In(whip.TipThickness ?? thickness * 0.5f, 0.005f, thickness, "tipThickness", path),
            Model(whip.SegmentModel, "segmentModel", path),
            KnotOf(whip, path),
            tip,
            tip == null ? 0f : HeldModel.Load(tip).Tip.Y * WhipShape.FittingScale,
            In(whip.SoundPitch ?? 1f, 0.5f, 2f, "soundPitch", path));
    }

    private static WhipKnot? KnotOf(ItemDefinition.WhipDefinition whip, string path)
    {
        if (whip.KnotModel == null && whip.KnotEvery == null) return null;
        return new WhipKnot(Model(whip.KnotModel, "knotModel", path),
            (int)In(whip.KnotEvery, 1f, WhipConfig.MaxSegments, "knotEvery", path));
    }

    private static string Model(string? model, string field, string path)
    {
        if (string.IsNullOrWhiteSpace(model))
            throw new InvalidOperationException($"Item '{path}' has a whip but no whip.{field}.");
        if (!File.Exists(model))
            throw new InvalidOperationException($"Item '{path}' has whip.{field} '{model}', which does not exist.");
        return model;
    }

    private static float In(float? value, float least, float most, string field, string path) =>
        value is { } v && v >= least && v <= most
            ? v
            : throw new InvalidOperationException($"Item '{path}' has whip.{field} {value}; expected {least}..{most}.");
}
