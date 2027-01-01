using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Effects.Garden;

/// <summary>
/// The heart of a garden gate taken apart, GL-free: the pieces its block's own tile is cut into, so that together they look
/// like the block and each can move (<see cref="GardenHeartMotion"/>). A piece is a thin slab on the front of a cell
/// centered on the origin, facing +Z. The first is always the frame of leaves round the heart, which withers with its cell.
/// </summary>
internal static class GardenHeartShapes
{
    internal const int Strips = 7;
    internal const int Petals = 8;
    internal const int Coils = 3;
    private const int Segments = 16;
    private const float Thick = 0.05f;
    private const float Front = 0.5f;

    /// <summary>The radius the heart of a gate of <paramref name="kind"/> fills of its tile.</summary>
    internal static float RadiusOf(GardenGateKind kind) => kind switch
    {
        GardenGateKind.Key => 0.365f,
        GardenGateKind.Puzzle => 0.42f,
        GardenGateKind.Fight => 0.48f,
        _ => 0.43f,
    };

    /// <summary>The pieces of the heart, cut from <paramref name="tile"/>: the frame, then
    /// <list type="bullet">
    /// <item>a key gate: its bronze plate;</item>
    /// <item>a puzzle gate: the two halves of the closed bud, the glowing middle and the petals that open;</item>
    /// <item>a fight gate: the coils of the knot from the inside out, then its hooks;</item>
    /// <item>any other: the strips of the carved disc from the top down.</item>
    /// </list></summary>
    internal static List<List<BakedQuad>> Cut(GardenGateKind kind, ushort tile)
    {
        var radius = RadiusOf(kind);
        var pieces = new List<List<BakedQuad>> { Frame(radius, tile) };
        switch (kind)
        {
            case GardenGateKind.Key:
                pieces.Add(Ring(0f, radius, tile));
                break;
            case GardenGateKind.Puzzle:
                pieces.Add(Half(radius, -1, tile));
                pieces.Add(Half(radius, 1, tile));
                pieces.Add(Ring(0f, 0.1f, tile));
                for (var i = 0; i < Petals; i++) pieces.Add(Petal(tile));
                break;
            case GardenGateKind.Fight:
                for (var i = 0; i < Coils; i++) pieces.Add(Ring(i * 0.1f, (i + 1) * 0.1f, tile));
                pieces.Add(Ring(Coils * 0.1f, radius, tile));
                break;
            default:
                for (var i = 0; i < Strips; i++) pieces.Add(Strip(radius, i, tile));
                break;
        }
        return pieces;
    }

    // The tile outside the circle, a trapezoid a segment from the circle to the cell's edge
    private static List<BakedQuad> Frame(float radius, ushort tile)
    {
        var quads = new List<BakedQuad>();
        for (var i = 0; i < Segments; i++)
        {
            Vector2 a = On(i), b = On(i + 1);
            AddSlab(quads, [a * radius, ToEdge(a), ToEdge(b), b * radius], tile, thick: 0f);
        }
        return quads;

        static Vector2 ToEdge(Vector2 way) => way * (0.5f / MathF.Max(MathF.Abs(way.X), MathF.Abs(way.Y)));
    }

    private static List<BakedQuad> Ring(float inner, float outer, ushort tile)
    {
        var quads = new List<BakedQuad>();
        for (var i = 0; i < Segments; i++)
        {
            Vector2 a = On(i), b = On(i + 1);
            AddSlab(quads, [a * inner, a * outer, b * outer, b * inner], tile);
        }
        return quads;
    }

    // The left (-1) or right (1) half of the disc, as fans about its middle
    private static List<BakedQuad> Half(float radius, int side, ushort tile)
    {
        var quads = new List<BakedQuad>();
        for (var i = 0; i < Segments / 2; i++)
        {
            var from = Segments / 4 * (side < 0 ? 1 : -1) + i;
            AddSlab(quads, [Vector2.Zero, On(from) * radius, On(from + 1) * radius, Vector2.Zero], tile);
        }
        return quads;
    }

    // The band of the disc `index` strips from the top, its ends following the circle
    private static List<BakedQuad> Strip(float radius, int index, ushort tile)
    {
        var quads = new List<BakedQuad>();
        const int steps = 3;
        var height = 2f * radius / Strips;
        for (var i = 0; i < steps; i++)
        {
            var top = radius - index * height - i * height / steps;
            var bottom = top - height / steps;
            float wideTop = HalfWidth(top), wideBottom = HalfWidth(bottom);
            AddSlab(quads, [new Vector2(wideBottom, bottom), new Vector2(wideTop, top), new Vector2(-wideTop, top),
                new Vector2(-wideBottom, bottom)], tile);
        }
        return quads;

        float HalfWidth(float y) => MathF.Sqrt(MathF.Max(0f, radius * radius - y * y));
    }

    // One petal standing up from the origin, in the bright middle of the bud's tile
    private static List<BakedQuad> Petal(ushort tile)
    {
        var quads = new List<BakedQuad>();
        Vector2 foot = new(0f, 0.04f), right = new(0.1f, 0.26f), tip = new(0f, 0.44f), left = new(-0.1f, 0.26f);
        AddSlab(quads, [foot, right, tip, left], tile, Thick * 0.5f,
            [Texel(15.5f, 22f), Texel(20f, 12f), Texel(15.5f, 4f), Texel(11f, 12f)]);
        return quads;

        static Vector2 Texel(float x, float y) => new(x / 32f, y / 32f);
    }

    private static Vector2 On(int segment)
    {
        var angle = segment * MathF.Tau / Segments;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }

    // A slab on the cell's front over the four corners, counterclockwise as seen from the front: its face, its back and
    // its four sides, each wearing the tile where it lies in it unless `uvs` says otherwise
    private static void AddSlab(List<BakedQuad> quads, Vector2[] corners, ushort tile, float thick = Thick,
        Vector2[]? uvs = null)
    {
        uvs ??= Array.ConvertAll(corners, c => new Vector2(0.5f + c.X, 0.5f - c.Y));
        var front = Array.ConvertAll(corners, c => new Vector3(c, Front));
        quads.Add(new BakedQuad(front, uvs, Vector3.UnitZ, 1, -1, false, true, tile));
        if (thick <= 0f) return;

        var back = Array.ConvertAll(corners, c => new Vector3(c, Front - thick));
        quads.Add(new BakedQuad([back[3], back[2], back[1], back[0]], [uvs[3], uvs[2], uvs[1], uvs[0]], -Vector3.UnitZ, 0, -1,
            false, true, tile));
        for (var i = 0; i < 4; i++)
        {
            var next = (i + 1) & 3;
            var along = corners[next] - corners[i];
            if (along.LengthSquared() < 1e-8f) continue;
            var normal = Vector3.Normalize(new Vector3(along.Y, -along.X, 0f));
            var face = MathF.Abs(normal.X) > MathF.Abs(normal.Y) ? normal.X > 0f ? 3 : 2 : normal.Y > 0f ? 4 : 5;
            quads.Add(new BakedQuad([front[i], back[i], back[next], front[next]], [uvs[i], uvs[i], uvs[next], uvs[next]],
                normal, face, -1, false, true, tile));
        }
    }
}
