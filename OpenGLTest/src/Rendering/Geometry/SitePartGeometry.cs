using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>What one building site looks like: the machine, the state it will stand in, which of its parts are in (a bit
/// each) and what its one part with a choice shows as (a block or item id, 0 for the machine's own texture).</summary>
internal readonly record struct SiteLook(CraftingRecipe Recipe, byte State, uint Filled, ushort Choice);

/// <summary>
/// Cuts a machine's model into the parts it is built from, GL-free: the quads of the parts that are in, to draw solid, and
/// those still missing, to draw see-through. A recipe whose ingredients say which textures of the model they are
/// (<see cref="CraftingRecipe.Ingredient.Shows"/>) is cut by texture; any other (a plain cube of one texture) into level
/// slices of equal height, one per ingredient with the last at the bottom. The part with a choice wears the texture of
/// the block chosen for it.
/// </summary>
internal static class SitePartGeometry
{
    private const float Epsilon = 1e-4f;

    internal static (List<BakedQuad> Solid, List<BakedQuad> Missing) Cut(in SiteLook look)
    {
        List<BakedQuad> solid = [], missing = [];
        var type = BlockType.ById[look.Recipe.ResultId]!;
        if (type.ModelForState(look.State)?.Emptied() is not { } model) return (solid, missing);
        var parts = look.Recipe.Ingredients;
        if (Array.Exists(parts, p => p.Shows != null))
        {
            foreach (var quad in model.Quads)
            {
                var part = Array.FindIndex(parts, p => p.Shows != null && Array.IndexOf(p.Shows, TextureAtlas.TileNames[quad.Tile]) >= 0);
                (part >= 0 && IsIn(look, part) ? solid : missing).Add(part >= 0 ? Worn(look, part, quad) : quad);
            }
            return (solid, missing);
        }

        for (var part = 0; part < parts.Length; part++)
        {
            var low = (parts.Length - 1 - part) / (float)parts.Length;
            var high = (parts.Length - part) / (float)parts.Length;
            var isIn = IsIn(look, part);
            foreach (var quad in model.Quads)
            {
                if (Slice(quad, low, high) is { } slice) (isIn ? solid : missing).Add(Worn(look, part, slice));
                // A slice that is in shows its cut face where its neighbor is still missing
                if (!isIn) continue;
                if (quad.Face == 4 && part > 0 && !IsIn(look, part - 1)) solid.Add(Worn(look, part, AtHeight(quad, high)));
                if (quad.Face == 5 && part < parts.Length - 1 && !IsIn(look, part + 1)) solid.Add(Worn(look, part, AtHeight(quad, low)));
            }
        }
        return (solid, missing);
    }

    private static bool IsIn(in SiteLook look, int part) => (look.Filled >> part & 1) != 0;

    // A quad of the part with a choice in the texture of the block chosen
    private static BakedQuad Worn(in SiteLook look, int part, BakedQuad quad) =>
        look.Recipe.Ingredients[part].HasAlternatives && look.Choice != 0 && BlockType.ById[look.Choice] is { FaceTiles.Length: 6 } chosen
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
