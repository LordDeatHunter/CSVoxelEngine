using System;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// An upright drum round one part of an island, in blocks from its center and ground level: what the spacing between
/// islands is measured by, close enough to the finished land without building it.
/// </summary>
internal readonly record struct SkyDisc(float X, float Z, float Radius, float Low, float High)
{
    /// <summary>The open air between this drum and another standing (<paramref name="dx"/>, <paramref name="dy"/>,
    /// <paramref name="dz"/>) off: 0 where they meet. Straight over one another they count
    /// <see cref="SkyIslandBodyConfig.OverheadSpace"/> closer.</summary>
    internal float GapTo(in SkyDisc other, float dx, float dy, float dz)
    {
        var x = other.X + dx - X;
        var z = other.Z + dz - Z;
        var across = MathF.Max(0f, MathF.Sqrt(x * x + z * z) - Radius - other.Radius);
        var over = MathF.Max(0f, MathF.Max(other.Low + dy - High, Low - other.High - dy) - SkyIslandBodyConfig.OverheadSpace);
        return MathF.Sqrt(across * across + over * over);
    }
}
