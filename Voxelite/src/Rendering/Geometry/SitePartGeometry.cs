using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>What one building site looks like: the machine, the state it will stand in, how many units of its parts are
/// in, and for its one part with a choice what it shows as (a block or item id, 0 for the machine's own texture) and how
/// many units of that are in.</summary>
internal readonly record struct SiteLook(CraftingRecipe Recipe, byte State, int Units, ushort Choice, int ChoiceUnits);

/// <summary>
/// Cuts a machine's model at the height the building has reached, GL-free: the quads below it, to draw solid, and those
/// above, to draw see-through. The share of the model's height that is solid is the share of all units of its parts that
/// are in, so a site missing anything has a ghost on top. The part with a choice is a level band across the cut, in the
/// texture of the block chosen for it: what of it is in at the foot of the model, what is missing at the foot of the ghost.
/// </summary>
internal static class SitePartGeometry
{
    private const float Epsilon = 1e-4f;

    internal static (List<BakedQuad> Solid, List<BakedQuad> Missing) Cut(in SiteLook look)
    {
        List<BakedQuad> solid = [], missing = [];
        var type = BlockType.ById[look.Recipe.ResultId]!;
        if (type.ModelForState(look.State)?.Emptied() is not { } model) return (solid, missing);
        var (total, choiceNeed) = (0, 0);
        foreach (var part in look.Recipe.Ingredients)
        {
            total += part.Count;
            if (part.HasAlternatives) choiceNeed = part.Count;
        }
        var (foot, head) = (float.MaxValue, float.MinValue);
        foreach (var quad in model.Quads)
        foreach (var p in quad.Positions)
            (foot, head) = (MathF.Min(foot, p.Y), MathF.Max(head, p.Y));
        float Height(int units) => foot + (head - foot) * units / total;

        var cut = Height(look.Units);
        var choiceMissing = choiceNeed - look.ChoiceUnits;
        // Bottom up: the choice that is in, the rest that is in, the choice still missing, the rest still missing
        Span<(int From, int To, bool Chosen)> bands =
        [
            (0, look.ChoiceUnits, true), (look.ChoiceUnits, look.Units, false),
            (look.Units, look.Units + choiceMissing, true), (look.Units + choiceMissing, total, false),
        ];
        foreach (var (from, to, chosen) in bands)
        {
            if (to <= from) continue;
            var (low, high, isIn) = (Height(from), Height(to), to <= look.Units);
            foreach (var quad in model.Quads)
                if (Slice(quad, low, high) is { } slice)
                    (isIn ? solid : missing).Add(chosen ? Worn(look, slice) : slice);
        }

        // A box the cut goes through is closed there, so what is in does not look hollow
        if (look.Units == 0) return (solid, missing);
        var capChosen = look.Units == look.ChoiceUnits;
        foreach (var quad in model.Quads)
            if (quad.Face == 4 && IsCutThrough(model.Quads, quad, cut))
                solid.Add(capChosen ? Worn(look, AtHeight(quad, cut)) : AtHeight(quad, cut));
        return (solid, missing);
    }

    // Whether a top face belongs to a box standing across the cut: one of the box's sides hangs from its edge below it
    private static bool IsCutThrough(BakedQuad[] quads, BakedQuad top, float cut)
    {
        var y = top.Positions[0].Y;
        if (y <= cut + Epsilon) return false;
        foreach (var side in quads)
        {
            if (side.Face >= 4) continue;
            var (low, high, onTop) = (float.MaxValue, float.MinValue, 0);
            foreach (var p in side.Positions)
            {
                (low, high) = (MathF.Min(low, p.Y), MathF.Max(high, p.Y));
                foreach (var corner in top.Positions)
                    if (Vector3.DistanceSquared(p, corner) < Epsilon * Epsilon) onTop++;
            }
            if (onTop >= 2 && low < cut - Epsilon && high <= y + Epsilon) return true;
        }
        return false;
    }

    // A quad of the part with a choice in the texture of the block chosen
    private static BakedQuad Worn(in SiteLook look, BakedQuad quad) =>
        look.Choice != 0 && BlockType.ById[look.Choice] is { FaceTiles.Length: 6 } chosen
            ? quad with { Tile = chosen.FaceTiles[quad.Face] }
            : quad;

    private static BakedQuad AtHeight(BakedQuad quad, float y) =>
        quad with { Positions = Array.ConvertAll(quad.Positions, p => p with { Y = y }) };

    // The share of a quad between two heights: an upright one is cut, a level one belongs to the slice it closes
    private static BakedQuad? Slice(BakedQuad quad, float low, float high)
    {
        var (bottom, top) = (float.MaxValue, float.MinValue);
        foreach (var p in quad.Positions) (bottom, top) = (MathF.Min(bottom, p.Y), MathF.Max(top, p.Y));
        if (top - bottom < Epsilon)
        {
            var middle = quad.Face == 4 ? top - Epsilon : top + Epsilon;
            return middle > low && middle < high ? quad : null;
        }
        if (top <= low + Epsilon || bottom >= high - Epsilon) return null;
        var positions = (Vector3[])quad.Positions.Clone();
        var uvs = (Vector2[])quad.Uvs.Clone();
        for (var i = 0; i < positions.Length; i++)
        {
            var corner = quad.Positions[i];
            var y = Math.Clamp(corner.Y, low, high);
            // The corner straight above or below, along whose edge this one moves
            var other = Array.FindIndex(quad.Positions, p => MathF.Abs(p.Y - corner.Y) > Epsilon
                && MathF.Abs(p.X - corner.X) < Epsilon && MathF.Abs(p.Z - corner.Z) < Epsilon);
            if (other < 0 || y == corner.Y) continue;
            var t = (y - corner.Y) / (quad.Positions[other].Y - corner.Y);
            positions[i] = corner with { Y = y };
            uvs[i] = Vector2.Lerp(quad.Uvs[i], quad.Uvs[other], t);
        }
        return quad with { Positions = positions, Uvs = uvs, IsFullFace = false };
    }
}
