using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// One reach of a winding lake (<see cref="WindingLakeSite"/>), or a grand lake's one (<see cref="Grand.GrandLakeSite"/>): a meandering center line through
/// (<see cref="X"/>, <see cref="Z"/>) along the unit direction (<see cref="DirX"/>, <see cref="DirZ"/>), running
/// <see cref="HalfLength"/> blocks either way, displaced sideways by two sine bends (wavenumbers <see cref="K1"/>,
/// <see cref="K2"/>, amplitudes <see cref="Amp1"/>, <see cref="Amp2"/>, phases <see cref="Phase1"/>,
/// <see cref="Phase2"/>). Its water is <see cref="HalfWidth"/> either side of the line, scaled along it by the width noise
/// read on row <see cref="WidthRow"/>, and its ends round off. A <see cref="HalfLength"/> of 0 (the <c>default</c>) is an
/// absent reach.
/// </summary>
internal readonly record struct LakeReach(
    float X,
    float Z,
    float DirX,
    float DirZ,
    float HalfLength,
    float HalfWidth,
    float K1,
    float Amp1,
    float Phase1,
    float K2,
    float Amp2,
    float Phase2,
    float WidthRow)
{
    /// <summary>Whether the reach exists.</summary>
    internal bool Exists => HalfLength > 0f;

    /// <summary>The center line's sideways offset at <paramref name="u"/> blocks along the reach.</summary>
    internal float Offset(float u) => Amp1 * MathF.Sin(K1 * u + Phase1) + Amp2 * MathF.Sin(K2 * u + Phase2);

    /// <summary>The center line's slope (sideways blocks per block along) at <paramref name="u"/>.</summary>
    internal float Slope(float u) => Amp1 * K1 * MathF.Cos(K1 * u + Phase1) + Amp2 * K2 * MathF.Cos(K2 * u + Phase2);

    /// <summary>The world point of the center line at <paramref name="u"/> blocks along the reach.</summary>
    internal (float X, float Z) PointAt(float u)
    {
        var v = Offset(u);
        return (X + DirX * u - DirZ * v, Z + DirZ * u + DirX * v);
    }

    /// <summary>The farthest any point of the center line lies from (<see cref="X"/>, <see cref="Z"/>).</summary>
    internal float LineReach => HalfLength + MathF.Abs(Amp1) + MathF.Abs(Amp2);

    /// <summary>
    /// Where (<paramref name="x"/>, <paramref name="z"/>) lies against the reach: <paramref name="u"/> the distance along
    /// it and the return value the distance from the center line (approximated across a bend by the sideways gap over the
    /// line's slope, which the bend amplitudes keep gentle), measured past either end to the end point of the line.
    /// </summary>
    internal float Distance(float x, float z, out float u)
    {
        var dx = x - X;
        var dz = z - Z;
        u = dx * DirX + dz * DirZ;
        var v = -dx * DirZ + dz * DirX;
        if (MathF.Abs(u) <= HalfLength)
        {
            var slope = Slope(u);
            return MathF.Abs(v - Offset(u)) / MathF.Sqrt(1f + slope * slope);
        }

        var end = MathF.CopySign(HalfLength, u);
        var du = u - end;
        var dv = v - Offset(end);
        return MathF.Sqrt(du * du + dv * dv);
    }
}
