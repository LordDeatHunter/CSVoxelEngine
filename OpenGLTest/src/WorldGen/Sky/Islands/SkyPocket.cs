using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// One niche in an island's rock (<see cref="SkyIslandPockets"/>): from <see cref="Mouth"/> on the surface it runs
/// <see cref="Depth"/> blocks along <see cref="Inward"/> and ends rounded, <see cref="HalfWide"/> to either side along
/// <see cref="Side"/> and <see cref="HalfTall"/> along the third axis, its outline bent by <see cref="Bend"/>. It is
/// narrower at the mouth than behind it, which leaves a lip.
/// </summary>
internal readonly record struct SkyPocket(Vector3 Mouth, Vector3 Inward, Vector3 Side, float HalfWide, float HalfTall, float Depth, float Bend)
{
    // How far before the surface it still cuts, so no crust is left where the rock bulges
    private const float Before = 3f;

    /// <summary>No cell of it lies farther from the mouth.</summary>
    internal float Reach => MathF.Sqrt(Depth * Depth + 1.5f * MathF.Max(HalfWide, HalfTall) * MathF.Max(HalfWide, HalfTall)) + 1f;

    /// <summary>How deep behind the mouth a point lies.</summary>
    internal float DepthOf(Vector3 at) => Vector3.Dot(at - Mouth, Inward);

    /// <summary>Whether the point lies in the pocket, <paramref name="wall"/> blocks wider and deeper than it is.</summary>
    internal bool Holds(Vector3 at, float wall = 0f)
    {
        var from = at - Mouth;
        var deep = Vector3.Dot(from, Inward) / (Depth + wall);
        if (deep >= 1f || deep * Depth < -Before) return false;
        var across = Vector3.Dot(from, Side) / (HalfWide + wall);
        var tall = Vector3.Dot(from, Vector3.Cross(Inward, Side)) / (HalfTall + wall);
        var turn = MathF.Atan2(tall, across);
        var outline = 1f + 0.1f * MathF.Sin(2f * turn + Bend) + 0.08f * MathF.Sin(3f * turn + 2.3f * Bend);
        var width = deep <= 0f ? SkyIslandBodyConfig.PocketMouth
            : MathUtils.Lerp(SkyIslandBodyConfig.PocketMouth, 1f, MathUtils.Clamp01(3f * deep)) * MathF.Sqrt(1f - deep * deep * deep);
        width *= outline;
        return across * across + tall * tall < width * width;
    }
}
