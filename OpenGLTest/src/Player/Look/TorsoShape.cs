using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Player.Look;

/// <summary>
/// The figure of a torso: how a female body differs from the one that was modeled, a narrower waist and a bust of
/// <paramref name="Bust"/> (<see cref="PlayerLook.Bust"/>). It moves the points of the torso's own faces and of everything worn
/// on them alike, by an amount that only depends on where a point lies seen from the front, over one grid of flat facets. So
/// whatever lay before the chest lies as far before it still, and no cloth needs to know of it. The default is the body as it
/// was modeled. GL-free.
/// </summary>
public readonly record struct TorsoShape(BodyType Body, int Bust)
{
    private const float Units = 16f;

    // The grid, in units of the model: columns out from the middle, rows up. Between its lines every facet is flat
    private static readonly float[] Columns = [0f, 1f, 2f, 3f, 3.9f];
    private static readonly float[] Rows = [13f, 14.1f, 15.3f, 16f, 17f, 18.1f, 19.2f, 20.2f, 21.2f];
    private const int FullestRow = 5;

    // The share of the bust's depth at each column and row (their product), and of the waist's at each row
    private static readonly float[] SwellAcross = [0.88f, 0.96f, 1f, 0.7f, 0f];
    private static readonly float[] SwellUp = [0f, 0f, 0f, 0.36f, 0.85f, 1f, 0.7f, 0.3f, 0f];
    private static readonly float[] WaistUp = [0f, 0.6f, 1f, 0.95f, 0.65f, 0.3f, 0f, 0f, 0f];

    // How far each size stands out, and how far the waist goes in on either side, in units
    private static readonly float[] Depths = [0f, 0.55f, 1f, 1.45f];
    private const float WaistDepth = 0.35f;

    // From here on back (units before the body's middle) a point follows the chest less, and behind the middle not at all
    private const float FrontZ = 1.5f;

    // Points closer to a grid line than this (blocks) lie on it
    private const float Snap = 1e-6f;

    /// <summary>The figure of a character that looks like <paramref name="look"/>.</summary>
    public static TorsoShape Of(PlayerLook look) => new(look.Body, look.Bust);

    /// <summary>Whether it is the body as it was modeled.</summary>
    public bool IsPlain => Body == BodyType.Male;

    /// <summary>How far the chest stands out where it is fullest, in blocks.</summary>
    public float ChestDepth => IsPlain ? 0f : Depths[Bust] / Units;

    /// <summary>How far the chest stands out at a point of the front, in blocks (model space).</summary>
    public float SwellAt(float x, float y)
    {
        x = MathF.Abs(x) * Units;
        y *= Units;
        if (ChestDepth == 0f || x >= Columns[^1] || y <= Rows[0] || y >= Rows[^1]) return 0f;
        var (column, row) = (LineBelow(Columns, x), LineBelow(Rows, y));
        // A facet's corners, from the one nearest to the fullest place
        var isAbove = row >= FullestRow;
        var (near, far) = isAbove ? (SwellUp[row], SwellUp[row + 1]) : (SwellUp[row + 1], SwellUp[row]);
        var (inner, outer) = (SwellAcross[column], SwellAcross[column + 1]);
        var across = Share(Columns, column, x);
        var away = isAbove ? Share(Rows, row, y) : 1f - Share(Rows, row, y);
        var edge = across >= away ? outer * near : inner * far;
        return ChestDepth * ((1f - MathF.Max(across, away)) * inner * near + MathF.Abs(across - away) * edge
                             + MathF.Min(across, away) * outer * far);
    }

    /// <summary>Where a point of the modeled torso lies on this one (model space, blocks).</summary>
    public Vector3 Place(Vector3 point)
    {
        if (IsPlain) return point;
        var swell = SwellAt(point.X, point.Y) * MathUtils.Clamp01(-point.Z * Units / FrontZ);
        var waist = WaistDepth / Units * WaistAt(point.Y * Units);
        var side = Math.Clamp(point.X * Units / Columns[^1], -1f, 1f);
        return new Vector3(point.X - side * waist, point.Y, point.Z - swell);
    }

    /// <summary>What is modeled on the torso, laid on this one: cut along the grid's lines, so it bends where the body does.</summary>
    internal PlayerRig.RigPart Lay(PlayerRig.RigPart part)
    {
        var laid = new PlayerRig.RigPart { Pivot = part.Pivot, Parent = part.Parent, RestAxes = part.RestAxes };
        foreach (var cube in part.Cubes)
        {
            var faces = new List<BbmodelGeometry.Face>();
            foreach (var face in cube.Outline())
                foreach (var piece in Pieces(face, part.Pivot))
                {
                    for (var i = 0; i < piece.Positions.Length; i++)
                        piece.Positions[i] = Place(piece.Positions[i]) - part.Pivot;
                    faces.Add(piece);
                }
            var points = faces.SelectMany(face => face.Positions).ToArray();
            laid.Cubes.Add(new PlayerRig.RigCube
            {
                Min = points.Aggregate(Vector3.Min), Max = points.Aggregate(Vector3.Max), Polygons = [.. faces],
            });
        }
        return laid;
    }

    // A face cut into triangles and those along the grid, in model space
    private static List<BbmodelGeometry.Face> Pieces(BbmodelGeometry.Face face, Vector3 pivot)
    {
        var pieces = new List<BbmodelGeometry.Face>();
        for (var i = 2; i < face.Positions.Length; i++)
            pieces.Add(new BbmodelGeometry.Face(
                [face.Positions[0] + pivot, face.Positions[i - 1] + pivot, face.Positions[i] + pivot],
                [face.Uvs[0], face.Uvs[i - 1], face.Uvs[i]]));
        foreach (var row in Rows) pieces = Cut(pieces, Vector3.UnitY, row / Units);
        foreach (var column in Columns)
        {
            pieces = Cut(pieces, Vector3.UnitX, column / Units);
            if (column > 0f) pieces = Cut(pieces, Vector3.UnitX, -column / Units);
        }
        return pieces.ConvertAll(piece => Cut([piece], DiagonalAt(piece, out var at), at)).SelectMany(halves => halves).ToList();
    }

    // The line across the facet a piece lies in, from its corner nearest to the fullest place: the way that rounds the chest
    private static Vector3 DiagonalAt(BbmodelGeometry.Face piece, out float at)
    {
        var middle = piece.Positions.Aggregate(Vector3.Add) / piece.Positions.Length * Units;
        at = float.PositiveInfinity;
        if (middle.Z >= 0f || MathF.Abs(middle.X) >= Columns[^1] || middle.Y <= Rows[0] || middle.Y >= Rows[^1]) return Vector3.UnitY;
        var (column, row) = (LineBelow(Columns, MathF.Abs(middle.X)), LineBelow(Rows, middle.Y));
        var (near, far) = row >= FullestRow ? (Rows[row], Rows[row + 1]) : (Rows[row + 1], Rows[row]);
        var side = MathF.Sign(middle.X);
        var normal = Vector3.Normalize(new Vector3(side * (far - near), Columns[column] - Columns[column + 1], 0f));
        at = Vector3.Dot(normal, new Vector3(side * Columns[column], near, 0f)) / Units;
        return normal;
    }

    private static List<BbmodelGeometry.Face> Cut(List<BbmodelGeometry.Face> pieces, Vector3 normal, float at)
    {
        var cut = new List<BbmodelGeometry.Face>(pieces.Count);
        foreach (var piece in pieces)
        {
            var heights = Array.ConvertAll(piece.Positions, point => Vector3.Dot(normal, point) - at);
            if (Array.TrueForAll(heights, height => height <= Snap) || Array.TrueForAll(heights, height => height >= -Snap))
            {
                cut.Add(piece);
                continue;
            }
            cut.Add(Side(piece, heights, 1f));
            cut.Add(Side(piece, heights, -1f));
        }
        return cut;
    }

    // What of a piece lies on one side of a line, its corners in the same order
    private static BbmodelGeometry.Face Side(BbmodelGeometry.Face piece, float[] heights, float side)
    {
        var (points, uvs) = (new List<Vector3>(), new List<Vector2>());
        for (var i = 0; i < heights.Length; i++)
        {
            var next = (i + 1) % heights.Length;
            if (heights[i] * side >= -Snap)
            {
                points.Add(piece.Positions[i]);
                uvs.Add(piece.Uvs[i]);
            }
            var crosses = MathF.Abs(heights[i]) > Snap && MathF.Abs(heights[next]) > Snap && heights[i] * heights[next] < 0f;
            if (!crosses) continue;
            var share = heights[i] / (heights[i] - heights[next]);
            points.Add(Vector3.Lerp(piece.Positions[i], piece.Positions[next], share));
            uvs.Add(Vector2.Lerp(piece.Uvs[i], piece.Uvs[next], share));
        }
        return new BbmodelGeometry.Face([.. points], [.. uvs]);
    }

    private static float WaistAt(float y)
    {
        if (y <= Rows[0] || y >= Rows[^1]) return 0f;
        var row = LineBelow(Rows, y);
        return MathUtils.Lerp(WaistUp[row], WaistUp[row + 1], Share(Rows, row, y));
    }

    private static int LineBelow(float[] lines, float at)
    {
        var line = lines.Length - 2;
        while (line > 0 && lines[line] > at) line--;
        return line;
    }

    private static float Share(float[] lines, int line, float at) => (at - lines[line]) / (lines[line + 1] - lines[line]);
}
