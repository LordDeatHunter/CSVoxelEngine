using System;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// One dome of a chamber: a half-ellipsoid standing on a floor, radius <see cref="Rx"/> along its heading
/// (<see cref="Cos"/>, <see cref="Sin"/>) and <see cref="Rz"/> across, <see cref="Height"/> over the floor at
/// <see cref="FloorY"/>, its apex leaning by (<see cref="LeanX"/>, <see cref="LeanZ"/>) per block of height. The floor
/// tilts by (<see cref="TiltX"/>, <see cref="TiltZ"/>) and its scree climbs up to <see cref="Scree"/> at the foot of the
/// wall, so no floor is a plane. <see cref="Distance"/> is an approximate signed distance: negative inside.
/// </summary>
internal readonly record struct ChamberDome(float X, float FloorY, float Z, float Rx, float Rz, float Height,
    float Cos, float Sin, float LeanX, float LeanZ, float TiltX, float TiltZ, float Scree)
{
    /// <summary>The farthest the dome reaches across from its floor center, leaning included.</summary>
    public float Reach => Rx + MathF.Max(MathF.Abs(LeanX), MathF.Abs(LeanZ)) * Height + 1f;

    /// <summary>The highest point of the dome.</summary>
    public float Top => FloorY + Height;

    /// <summary>The floor's height at (x, z) before the roll and the scree.</summary>
    public float FloorAt(float x, float z) => FloorY + TiltX * (x - X) + TiltZ * (z - Z);

    /// <summary>
    /// The signed distance of (x, y, z) to the dome, its floor raised by <paramref name="roll"/>; also how high the
    /// point stands over the floor (for the wall noise, which spares the floor).
    /// </summary>
    public float Distance(float x, float y, float z, float roll, out float above)
    {
        var h = y - FloorY;
        var dx = x - X - LeanX * h;
        var dz = z - Z - LeanZ * h;
        var u = (dx * Cos + dz * Sin) / Rx;
        var v = (dz * Cos - dx * Sin) / Rz;
        var radial2 = u * u + v * v;
        var w = h / Height;
        var shell = (MathF.Sqrt(radial2 + w * w) - 1f) * MathF.Min(Rz, Height);
        // Scree: the floor climbs toward the wall over the outer quarter of the radius
        var edge = MathUtils.SmoothStep(0.55f, 1f, MathF.Sqrt(radial2));
        var floor = FloorAt(x, z) + roll + Scree * edge * edge;
        above = y - floor;
        return MathF.Max(shell, -above);
    }
}
