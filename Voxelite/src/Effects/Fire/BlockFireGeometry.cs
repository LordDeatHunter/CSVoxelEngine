using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Data;

namespace VoxelEngine.Effects.Fire;

/// <summary>
/// Turns one burning cell's own mesh (<c>CellMesher</c>: the quads its chunk draws, so a stair's steps, a fence's
/// post and rails, a trunk's taper, and only the faces a neighbor does not hide) into the fire drawn on it, GL-free:
/// a char quad on every face, a flame sheet licking up every exposed side and two crossed sheets standing on every
/// top. A slanted quad (a cross plant's diagonals) keeps its own plane, one sheet for its two sides. Every four
/// vertices make one quad (0-1-2, 0-2-3), as the mesher's do. <see cref="AppendSpark"/> is the small flame a strike
/// leaves on a face of a block that does not burn.
/// </summary>
public static class BlockFireGeometry
{
    // How far a char quad floats off its face and a flame sheet stands off it, in blocks
    private const float CharLift = 0.004f;
    private const float SheetLift = 0.03f;

    // A face narrower or lower than this (two texels) carries no flame of its own
    private const float MinExtent = 2f / 32f;

    /// <summary>
    /// Appends the fire of the cell at <paramref name="origin"/> whose mesh is <paramref name="cell"/> (cell-local,
    /// quads of four vertices) to <paramref name="into"/>. <paramref name="start"/> and <paramref name="duration"/>
    /// are its burn on the renderer's clock.
    /// </summary>
    public static void Append(List<FireVertex> into, IReadOnlyList<Vertex> cell, Vector3 origin, float start, float duration)
    {
        var seed = SeedOf(origin);
        Span<Vector3> corners = stackalloc Vector3[4];
        for (var q = 0; q + 3 < cell.Count; q += 4)
        {
            for (var i = 0; i < 4; i++) corners[i] = cell[q + i].Position + origin;
            var normal = NormalOf(cell[q], corners, out var ownPlane);

            // The char lies on the face itself; a swaying leaf or plant moves under it, so it gets flames only
            if (!cell[q].IsSwaying)
                for (var i = 0; i < 4; i++)
                    into.Add(new FireVertex
                    {
                        Position = corners[i] + normal * CharLift, Uv = cell[q + i].Uv, Layer = cell[q + i].Layer,
                        Mode = FireVertex.CharMode, Seed = seed, Start = start, Duration = duration,
                    });

            var sheetSeed = Fract(seed + q * 0.137f);
            if (normal.Y > 0.5f) AppendTop(into, corners, sheetSeed, start, duration);
            else if (normal.Y > -0.5f && !(ownPlane && HasEarlierTwin(cell, q, normal)))
                AppendSide(into, corners, normal, sheetSeed, start, duration);
        }
    }

    // Whether a quad before the one at q lies on the same spot of the same plane: a flat element's other side, which
    // already carries the flame both sides show
    private static bool HasEarlierTwin(IReadOnlyList<Vertex> cell, int q, Vector3 normal)
    {
        var middle = MiddleOf(cell, q);
        for (var other = 0; other < q; other += 4)
        {
            if (Vector3.DistanceSquared(MiddleOf(cell, other), middle) > 1e-6f) continue;
            var cross = Vector3.Cross(cell[other + 1].Position - cell[other].Position,
                cell[other + 3].Position - cell[other].Position);
            if (MathF.Abs(Vector3.Dot(Vector3.Normalize(cross), normal)) > 0.999f) return true;
        }
        return false;
    }

    private static Vector3 MiddleOf(IReadOnlyList<Vertex> cell, int q) =>
        (cell[q].Position + cell[q + 1].Position + cell[q + 2].Position + cell[q + 3].Position) * 0.25f;

    /// <summary>Appends the small flame on <paramref name="face"/> (an index into <c>Chunk.CubeFaces</c>) of the
    /// cell at <paramref name="origin"/>: it burns for <paramref name="duration"/> from <paramref name="start"/>.</summary>
    public static void AppendSpark(List<FireVertex> into, Vector3 origin, int face, float start, float duration)
    {
        const float width = 0.34f;
        const float height = 0.3f;
        var normal = Chunk.CubeFaces[face].normal;
        var seed = SeedOf(origin);
        var foot = origin + new Vector3(0.5f) + normal * (0.5f + SheetLift);
        // On a wall it licks up from a little under the struck point; under a ceiling it hangs just below it
        if (normal.Y < 0.5f) foot.Y -= normal.Y < -0.5f ? 0.3f : 0.12f;
        AppendSheet(into, foot, Vector3.UnitX, width, height, taper: 1f, seed, start, duration);
        AppendSheet(into, foot, Vector3.UnitZ, width, height, taper: 1f, Fract(seed + 0.5f), start, duration);
    }

    /// <summary>
    /// Appends the flames of a burning cell whose chunk draws nothing for it (a chest, drawn as an object): sheets up
    /// the four sides and off the top of the box <paramref name="min"/>..<paramref name="max"/> (cell-local), with no
    /// char, since there is no face of the chunk's to char.
    /// </summary>
    public static void AppendBox(List<FireVertex> into, Vector3 origin, Vector3 min, Vector3 max, float start, float duration)
    {
        var seed = SeedOf(origin);
        Span<Vector3> corners = stackalloc Vector3[4];
        for (var face = 0; face < 6; face++)
        {
            var normal = Chunk.CubeFaces[face].normal;
            if (normal.Y < -0.5f) continue;
            // The face's four corners: the box corners on the side its normal points to
            var n = 0;
            for (var corner = 0; corner < 8 && n < 4; corner++)
            {
                var pick = new Vector3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1);
                if (Vector3.Dot(pick * 2f - Vector3.One, normal) < 0.5f) continue;
                corners[n++] = origin + min + pick * (max - min);
            }
            var sheetSeed = Fract(seed + face * 0.137f);
            if (normal.Y > 0.5f) AppendTop(into, corners, sheetSeed, start, duration);
            else AppendSide(into, corners, normal, sheetSeed, start, duration);
        }
    }

    // A sheet over the whole width of a side face or plane, through its middle, from its foot to a little over its top
    private static void AppendSide(List<FireVertex> into, ReadOnlySpan<Vector3> corners, Vector3 normal, float seed,
        float start, float duration)
    {
        var flat = new Vector3(normal.X, 0f, normal.Z);
        if (flat.LengthSquared() < 1e-4f) return;
        var tangent = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, flat));
        float minY = float.MaxValue, maxY = float.MinValue, min = float.MaxValue, max = float.MinValue;
        foreach (var corner in corners)
        {
            minY = MathF.Min(minY, corner.Y);
            maxY = MathF.Max(maxY, corner.Y);
            var along = Vector3.Dot(corner, tangent);
            min = MathF.Min(min, along);
            max = MathF.Max(max, along);
        }
        var width = max - min;
        var height = maxY - minY;
        if (width < MinExtent || height < MinExtent) return;

        var middle = (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25f;
        var at = middle + tangent * ((min + max) * 0.5f - Vector3.Dot(middle, tangent));
        at.Y = minY;
        AppendSheet(into, at + Vector3.Normalize(flat) * SheetLift, tangent, width, height, taper: 0f, seed, start, duration);
    }

    // Two crossed sheets standing on a top face, each as wide as the face is that way
    private static void AppendTop(List<FireVertex> into, ReadOnlySpan<Vector3> corners, float seed, float start, float duration)
    {
        var min = corners[0];
        var max = corners[0];
        foreach (var corner in corners)
        {
            min = Vector3.Min(min, corner);
            max = Vector3.Max(max, corner);
        }
        var size = max - min;
        if (size.X < MinExtent || size.Z < MinExtent) return;
        var foot = new Vector3((min.X + max.X) * 0.5f, max.Y, (min.Z + max.Z) * 0.5f);
        AppendSheet(into, foot, Vector3.UnitX, size.X, TopHeight(size.X), taper: 1f, seed, start, duration);
        AppendSheet(into, foot, Vector3.UnitZ, size.Z, TopHeight(size.Z), taper: 1f, Fract(seed + 0.41f), start, duration);
    }

    /// <summary>How high the flame standing on a top face <paramref name="width"/> blocks wide plays: a whole
    /// block's top carries a flame most of a block high, a fence post's a small one.</summary>
    public static float TopHeight(float width) => 0.2f + 0.5f * MathF.Min(width, 1f);

    // One upright sheet: its foot's middle at `foot`, running along `tangent`, the quad a third higher than the
    // height its tongues play around so their tips and the flecks they throw fit
    private static void AppendSheet(List<FireVertex> into, Vector3 foot, Vector3 tangent, float width, float height,
        float taper, float seed, float start, float duration)
    {
        var top = height * 1.35f + 0.2f;
        var half = tangent * (width * 0.5f);
        Span<(Vector3 Position, Vector2 Uv)> quad =
        [
            (foot - half, new Vector2(0f, 0f)),
            (foot + half, new Vector2(width, 0f)),
            (foot + half + Vector3.UnitY * top, new Vector2(width, top)),
            (foot - half + Vector3.UnitY * top, new Vector2(0f, top)),
        ];
        foreach (var (position, uv) in quad)
            into.Add(new FireVertex
            {
                Position = position, Uv = uv, Mode = FireVertex.FlameMode, Seed = seed, Start = start,
                Duration = duration, Width = width, Height = height, Taper = taper,
            });
    }

    // The face's outward normal: the quad's own, turned to the side the mesher named, so a slanted quad keeps its
    // slant. A quad whose named side is not one of its own (a leaf's fringe fins, lit as the face they grow from)
    // keeps the named one and is no plane of its own.
    private static Vector3 NormalOf(in Vertex first, ReadOnlySpan<Vector3> corners, out bool ownPlane)
    {
        var cross = Vector3.Cross(corners[1] - corners[0], corners[3] - corners[0]);
        var own = cross.LengthSquared() > 1e-10f ? Vector3.Normalize(cross) : Vector3.UnitY;
        ownPlane = true;
        var code = first.Normal & 7;
        if (code >= 6) return own;
        var named = Chunk.CubeFaces[code].normal;
        var agreement = Vector3.Dot(own, named);
        ownPlane = MathF.Abs(agreement) > 0.3f;
        if (!ownPlane) return named;
        return agreement < 0f ? -own : own;
    }

    private static float SeedOf(Vector3 origin) => Fract(origin.X * 0.371f + origin.Y * 0.593f + origin.Z * 0.817f);

    private static float Fract(float value) => value - MathF.Floor(value);
}
