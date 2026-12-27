using System;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// A round tube along a bent line between two points, in blocks from the island's center and ground level: a neck or an
/// arch of rock, or with <see cref="Hollow"/> a hole cut through the body. <see cref="Bow"/> is how far its middle
/// stands over the straight line.
/// </summary>
internal readonly record struct SkyTube(float X0, float Y0, float Z0, float X1, float Y1, float Z1, float Bow, float Radius,
    bool Hollow)
{
    private const int Pieces = 8;

    /// <summary>The points its line runs through, what <see cref="DensityAt"/> measures from.</summary>
    internal (float X, float Y, float Z)[] Line()
    {
        var pieces = Bow == 0f ? 1 : Pieces;
        var line = new (float X, float Y, float Z)[pieces + 1];
        for (var i = 0; i <= pieces; i++) line[i] = PointAt(i / (float)pieces);
        return line;
    }

    /// <summary>1 on the tube's <paramref name="line"/>, 0 on its surface, under 0 outside.</summary>
    internal float DensityAt((float X, float Y, float Z)[] line, float x, float y, float z)
    {
        var nearest = float.MaxValue;
        for (var i = 1; i < line.Length; i++) nearest = MathF.Min(nearest, DistanceSquared(x, y, z, line[i - 1], line[i]));

        return 1f - MathF.Sqrt(nearest) / Radius;
    }

    private (float X, float Y, float Z) PointAt(float t) => (MathUtils.Lerp(X0, X1, t),
        MathUtils.Lerp(Y0, Y1, t) + Bow * MathF.Sqrt(MathF.Max(0f, 4f * t * (1f - t))), MathUtils.Lerp(Z0, Z1, t));

    private static float DistanceSquared(float x, float y, float z, (float X, float Y, float Z) a, (float X, float Y, float Z) b)
    {
        float abx = b.X - a.X, aby = b.Y - a.Y, abz = b.Z - a.Z;
        float apx = x - a.X, apy = y - a.Y, apz = z - a.Z;
        var t = MathUtils.Clamp01((apx * abx + apy * aby + apz * abz) / MathF.Max(1e-4f, abx * abx + aby * aby + abz * abz));
        float dx = apx - t * abx, dy = apy - t * aby, dz = apz - t * abz;
        return dx * dx + dy * dy + dz * dz;
    }
}
