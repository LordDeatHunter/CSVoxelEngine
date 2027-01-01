using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// One drawn face (a quad, or a lone triangle) of the geometry <see cref="BlockCutter"/> cuts: its corners, and for one
/// that lies flat on an axis the direction it looks (<see cref="Side"/>, a <see cref="Chunk.CubeFaces"/> index, -1 for
/// any other) and where (<see cref="Plane"/>).
/// </summary>
internal readonly struct PieceFace
{
    private readonly Vertex _a, _b, _c, _d;

    internal int Count { get; }
    internal int Side { get; }
    internal float Plane { get; }
    internal float Area { get; }

    internal Vertex this[int i] => i switch { 0 => _a, 1 => _b, 2 => _c, _ => _d };

    private PieceFace(in Vertex a, in Vertex b, in Vertex c, in Vertex d, int count)
    {
        (_a, _b, _c, _d, Count) = (a, b, c, d, count);
        Area = (Vector3.Cross(b.Position - a.Position, c.Position - a.Position).Length()
                + (count == 4 ? Vector3.Cross(c.Position - a.Position, d.Position - a.Position).Length() : 0f)) * 0.5f;
        Side = a.Normal & 7;
        if (Side > 5)
        {
            Side = -1;
            return;
        }
        var axis = AxisOf(Side);
        Plane = a.Position[axis];
        // A face snapped to its dominant axis (a spun pebble) is not flat on it
        for (var i = 1; i < count; i++)
            if (MathF.Abs(this[i].Position[axis] - Plane) > 1e-4f)
                Side = -1;
    }

    /// <summary>Replaces <paramref name="faces"/> with the faces the index list draws, two triangles of one quad as one.</summary>
    internal static void Gather(List<Vertex> vertices, List<uint> indices, List<PieceFace> faces)
    {
        faces.Clear();
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            Vertex a = vertices[(int)indices[i]], b = vertices[(int)indices[i + 1]], c = vertices[(int)indices[i + 2]];
            if (i + 5 < indices.Count && indices[i + 3] == indices[i] && indices[i + 4] == indices[i + 2])
            {
                faces.Add(new PieceFace(a, b, c, vertices[(int)indices[i + 5]], 4));
                i += 3;
                continue;
            }
            faces.Add(new PieceFace(a, b, c, c, 3));
        }
    }

    /// <summary>The axis (0 X, 1 Y, 2 Z) a side looks along, and which way.</summary>
    internal static int AxisOf(int side) => (side >> 1) switch { 0 => 2, 1 => 0, _ => 1 };
    internal static float SignOf(int side) => side is 1 or 3 or 4 ? 1f : -1f;

    /// <summary>Where <paramref name="box"/>'s <paramref name="side"/> lies along its axis.</summary>
    internal static float PlaneOf(in BlockHitbox box, int side) =>
        SignOf(side) > 0f ? box.Max[AxisOf(side)] : box.Min[AxisOf(side)];

    internal static float AreaOf(in BlockHitbox box, int side)
    {
        var axis = AxisOf(side);
        return box.Size[(axis + 1) % 3] * box.Size[(axis + 2) % 3];
    }

    internal static float AreaOf(List<Vertex> polygon)
    {
        var sum = Vector3.Zero;
        for (var i = 2; i < polygon.Count; i++)
            sum += Vector3.Cross(polygon[i - 1].Position - polygon[0].Position, polygon[i].Position - polygon[0].Position);
        return sum.Length() * 0.5f;
    }

    /// <summary>Whether the face lies in or on <paramref name="box"/>.</summary>
    internal bool LiesIn(in BlockHitbox box)
    {
        for (var i = 0; i < Count; i++)
            if (!Holds(box, this[i].Position)) return false;
        return true;
    }

    /// <summary>Whether <paramref name="box"/> holds the point, a hair of slack included.</summary>
    internal static bool Holds(in BlockHitbox box, Vector3 p)
    {
        const float slack = 0.02f;
        return p.X >= box.Min.X - slack && p.Y >= box.Min.Y - slack && p.Z >= box.Min.Z - slack
               && p.X <= box.Max.X + slack && p.Y <= box.Max.Y + slack && p.Z <= box.Max.Z + slack;
    }

    /// <summary>Whether this face is a layer drawn on <paramref name="other"/>: the same place, looking the same way.</summary>
    internal bool LiesOver(in PieceFace other)
    {
        const float slack = 0.02f;
        var mine = (_a.Position + _b.Position + _c.Position + _d.Position) * 0.25f;
        var theirs = (other._a.Position + other._b.Position + other._c.Position + other._d.Position) * 0.25f;
        return Side == other.Side && Vector3.DistanceSquared(mine, theirs) < slack * slack;
    }

    /// <summary>The vertex <paramref name="t"/> of the way from one to another of the same face.</summary>
    internal static Vertex Between(in Vertex start, in Vertex end, float t)
    {
        var color = 0u;
        for (var shift = 0; shift < 32; shift += 8)
        {
            var channel = MathUtils.Lerp((start.PackedColor >> shift) & 255u, (end.PackedColor >> shift) & 255u, t);
            color |= (uint)MathF.Round(channel) << shift;
        }
        return start with
        {
            Position = Vector3.Lerp(start.Position, end.Position, t),
            Uv = Vector2.Lerp(start.Uv, end.Uv, t),
            PackedColor = color,
        };
    }

    /// <summary>
    /// A corner of a fresh cut looking to <paramref name="side"/>, dressed in this face: the face's texture carried on to
    /// the point (a tile repeats, so it may run past the face), its tint, and the brightness of a face looking that way,
    /// a little darker than the block's skin. Nothing of the face's own light, wind or water comes with it.
    /// </summary>
    internal Vertex CutVertex(Vector3 position, int side)
    {
        int axis = AxisOf(Side), cutAxis = AxisOf(side);
        // Along a cut on another axis than the face, the two directions the cut runs in stand in for the face's own
        Vector3 at = position;
        if (axis != cutAxis) (at[axis], at[cutAxis]) = (position[cutAxis], position[axis]);

        int u = (axis + 1) % 3, v = (axis + 2) % 3;
        Vector3 e1 = _b.Position - _a.Position, e2 = _d.Position - _a.Position, to = at - _a.Position;
        var det = e1[u] * e2[v] - e1[v] * e2[u];
        var s = (to[u] * e2[v] - to[v] * e2[u]) / det;
        var t = (e1[u] * to[v] - e1[v] * to[u]) / det;

        var brightest = _a.PackedColor;
        for (var i = 1; i < Count; i++)
            if ((this[i].PackedColor & 0xFF00u) > (brightest & 0xFF00u)) brightest = this[i].PackedColor;
        var gain = CrumbleConfig.CutFaceShade * ChunkFaceTables.FaceBrightness[side] / ChunkFaceTables.FaceBrightness[Side];
        // The alpha byte of a swaying face is its sway weight, which a cut does not have
        var color = _a.IsSwaying ? 0xFF000000u : brightest & 0xFF000000u;
        for (var shift = 0; shift < 24; shift += 8)
            color |= (uint)MathF.Min(255f, ((brightest >> shift) & 255u) * gain) << shift;

        return _a with
        {
            Position = position,
            Uv = _a.Uv + (_b.Uv - _a.Uv) * s + (_d.Uv - _a.Uv) * t,
            PackedColor = color,
            Normal = (byte)(side | (_a.Normal & 16)),
            LightTint = 0,
            WaterSurface = 0,
        };
    }
}
