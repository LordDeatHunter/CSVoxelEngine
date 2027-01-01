using System;
using System.Numerics;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// One piece of a <see cref="FaceCluster"/>, in its face's own space: X and Y run along the face's two edges from its
/// center, Z out of the face. A piece roots <see cref="SurfaceShadingConfig.ClusterInset"/> behind the face. A spike is a
/// tapering shaft of flat sides with a pyramid for a point, or just the pyramid when it is short; a rock is a squat
/// frustum with a flat top. Neither has a bottom, which nothing could see.
/// </summary>
/// <param name="Root">Where the axis crosses the face.</param>
/// <param name="Axis">Unit direction the piece grows in.</param>
/// <param name="Length">From the face to the tip or the flat top, along the axis.</param>
/// <param name="Radius">From the axis to an edge of the base.</param>
/// <param name="Turn">Angle of the first edge around the axis, in radians.</param>
/// <param name="Sides">Number of flat sides.</param>
/// <param name="TopRadius">From the axis to an edge of the flat top; 0 for a spike, which ends in a point.</param>
/// <param name="Uneven">How far in a corner may sit, as a share of the radius; 0 for a regular piece.</param>
internal readonly record struct ClusterPiece(Vector2 Root, Vector3 Axis, float Length, float Radius, float Turn, int Sides,
    float TopRadius = 0f, float Uneven = 0f)
{
    /// <summary>Whether the piece is a rock with a flat top rather than a pointed spike.</summary>
    public bool HasFlatTop => TopRadius > 0f;

    private bool HasShaft => !HasFlatTop && Length >= SurfaceShadingConfig.CrystalShaftLength;

    /// <summary>Number of flat facets: one per side, one more per side for a spike with a shaft, and the quads a rock's
    /// top takes (a polygon of n corners is cut into quads, with a triangle left over when n is odd).</summary>
    public int FacetCount => HasFlatTop ? Sides + (Sides - 1) / 2 : HasShaft ? Sides * 2 : Sides;

    /// <summary>Whether facet <paramref name="index"/> is part of a rock's flat top.</summary>
    public bool IsTop(int index) => HasFlatTop && index >= Sides;

    /// <summary>
    /// The four corners of facet <paramref name="index"/>, wound counterclockwise seen from outside, with their UVs in
    /// blocks: X across the facet from its middle, Y down the axis from the tip, and for a flat top both from its middle.
    /// A triangle's last two corners are the same point. Returns the facet's outward unit normal.
    /// <paramref name="edges"/> are the piece's own (<see cref="Edges"/>).
    /// </summary>
    public Vector3 Facet(int index, ReadOnlySpan<Edge> edges, Span<Vector3> corners, Span<Vector2> uvs)
    {
        if (IsTop(index)) return Top(index - Sides, edges, corners, uvs);

        var side = index % Sides;
        var reachesTip = !HasShaft || index >= Sides;
        var shoulder = HasShaft ? Length * SurfaceShadingConfig.CrystalShoulderShare : -SurfaceShadingConfig.ClusterInset;
        var shoulderRadius = HasShaft ? Radius * SurfaceShadingConfig.CrystalShoulderRadius : Radius;
        var low = reachesTip ? shoulder : -SurfaceShadingConfig.ClusterInset;
        var lowRadius = reachesTip ? shoulderRadius : Radius;
        var high = reachesTip ? Length : shoulder;
        var highRadius = reachesTip ? TopRadius : shoulderRadius;

        corners[0] = Point(low, lowRadius, side, edges);
        corners[1] = Point(low, lowRadius, side + 1, edges);
        corners[2] = Point(high, highRadius, side + 1, edges);
        corners[3] = Point(high, highRadius, side, edges);

        var lowHalf = Vector3.Distance(corners[0], corners[1]) * 0.5f;
        var highHalf = Vector3.Distance(corners[3], corners[2]) * 0.5f;
        uvs[0] = new Vector2(-lowHalf, Length - low);
        uvs[1] = new Vector2(lowHalf, Length - low);
        uvs[2] = new Vector2(highHalf, Length - high);
        uvs[3] = new Vector2(-highHalf, Length - high);

        return Vector3.Normalize(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]));
    }

    // Quad `index` of the flat top, all of them fanned out from edge 0. On a wall X runs up and Y to the left, so the
    // tile's rows run down the wall and its columns to the right, as on the block's own face
    private Vector3 Top(int index, ReadOnlySpan<Edge> edges, Span<Vector3> corners, Span<Vector2> uvs)
    {
        var middle = Root + new Vector2(Axis.X, Axis.Y) * Length;
        for (var j = 0; j < 4; j++)
        {
            corners[j] = Point(Length, TopRadius, j == 0 ? 0 : Math.Min(2 * index + j, Sides - 1), edges);
            uvs[j] = new Vector2(middle.Y - corners[j].Y, middle.X - corners[j].X);
        }
        return Axis;
    }

    /// <summary>One edge up the piece's side: its unit direction out from the axis, and the share of a radius it stands at.</summary>
    internal readonly record struct Edge(Vector3 Out, float Share);

    /// <summary>Fills in the piece's edges, one a side, which every facet's corners lie on, and returns that part of
    /// <paramref name="edges"/>.</summary>
    public ReadOnlySpan<Edge> Edges(Span<Edge> edges)
    {
        var across = Vector3.Normalize(Vector3.UnitX - Axis * Axis.X);
        var up = Vector3.Cross(Axis, across);
        for (var corner = 0; corner < Sides; corner++)
        {
            var (sin, cos) = MathF.SinCos(Turn + corner * MathF.Tau / Sides);
            // Each corner its own share of the way in, the same one at every height, so the sides stay flat
            edges[corner] = new Edge(across * cos + up * sin, 1f - Uneven * (0.5f + 0.5f * MathF.Cos(Turn * 5f + corner * 2.4f)));
        }
        return edges[..Sides];
    }

    // The point `along` the axis from the face and `radius` out from it, on edge `edge`
    private Vector3 Point(float along, float radius, int edge, ReadOnlySpan<Edge> edges)
    {
        // The last side ends exactly on the first edge
        var (way, share) = edges[edge % Sides];
        return new Vector3(Root, 0f) + Axis * along + way * (radius * share);
    }
}
