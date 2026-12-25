using System;
using System.Numerics;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// One spike of a <see cref="CrystalCluster"/>, in its face's own space: X and Y run along the face's two edges from its
/// center, Z out of the face. A spike roots <see cref="SurfaceShadingConfig.CrystalInset"/> behind the face and is a
/// tapering shaft of flat sides with a pyramid for a point, or just the pyramid when it is short.
/// </summary>
/// <param name="Root">Where the axis crosses the face.</param>
/// <param name="Axis">Unit direction the spike grows in.</param>
/// <param name="Length">From the face to the tip, along the axis.</param>
/// <param name="Radius">From the axis to an edge of the base.</param>
/// <param name="Turn">Angle of the first edge around the axis, in radians.</param>
/// <param name="Sides">Number of flat sides.</param>
internal readonly record struct CrystalSpike(Vector2 Root, Vector3 Axis, float Length, float Radius, float Turn, int Sides)
{
    private bool HasShaft => Length >= SurfaceShadingConfig.CrystalShaftLength;

    /// <summary>Number of flat facets: one per side for the point, and one per side for the shaft if there is one.</summary>
    public int FacetCount => HasShaft ? Sides * 2 : Sides;

    /// <summary>
    /// The four corners of facet <paramref name="index"/>, wound counterclockwise seen from outside, with their UVs in
    /// blocks: X across the facet from its middle, Y down the axis from the tip. A facet of the point is a triangle
    /// whose last two corners are both the tip. Returns the facet's outward unit normal.
    /// </summary>
    public Vector3 Facet(int index, Span<Vector3> corners, Span<Vector2> uvs)
    {
        var side = index % Sides;
        var isPoint = !HasShaft || index >= Sides;
        var shoulder = HasShaft ? Length * SurfaceShadingConfig.CrystalShoulderShare : -SurfaceShadingConfig.CrystalInset;
        var shoulderRadius = HasShaft ? Radius * SurfaceShadingConfig.CrystalShoulderRadius : Radius;
        var low = isPoint ? shoulder : -SurfaceShadingConfig.CrystalInset;
        var lowRadius = isPoint ? shoulderRadius : Radius;
        var high = isPoint ? Length : shoulder;
        var highRadius = isPoint ? 0f : shoulderRadius;

        corners[0] = Point(low, lowRadius, side);
        corners[1] = Point(low, lowRadius, side + 1);
        corners[2] = Point(high, highRadius, side + 1);
        corners[3] = Point(high, highRadius, side);

        // Half a side of the base polygon per unit of radius
        var halfSide = MathF.Sin(MathF.PI / Sides);
        uvs[0] = new Vector2(-lowRadius * halfSide, Length - low);
        uvs[1] = new Vector2(lowRadius * halfSide, Length - low);
        uvs[2] = new Vector2(highRadius * halfSide, Length - high);
        uvs[3] = new Vector2(-highRadius * halfSide, Length - high);

        return Vector3.Normalize(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]));
    }

    // The point `along` the axis from the face and `radius` out from it, on edge `edge`
    private Vector3 Point(float along, float radius, int edge)
    {
        var across = Vector3.Normalize(Vector3.UnitX - Axis * Axis.X);
        var up = Vector3.Cross(Axis, across);
        // The last side ends exactly on the first edge
        var (sin, cos) = MathF.SinCos(Turn + edge % Sides * MathF.Tau / Sides);
        return new Vector3(Root, 0f) + Axis * along + (across * cos + up * sin) * radius;
    }
}
