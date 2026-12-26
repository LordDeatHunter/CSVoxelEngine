using System;
using System.Numerics;

namespace VoxelEngine.Particles.Sprites;

/// <summary>
/// The way a particle called to a point flies: from <see cref="FromRadius"/> out it winds <see cref="Turns"/> times round
/// the upright axis through <see cref="Center"/> while it closes in, slowly at first and fast at the end, its height
/// running from <see cref="FromHeight"/> to <see cref="ToHeight"/> over the center. GL-free.
/// </summary>
public readonly record struct SpiralPath(Vector3 Center, float FromRadius, float ToRadius, float FromHeight, float ToHeight,
    float Angle, float Turns)
{
    /// <summary>Where on the path <paramref name="progress"/> (0 the far end, 1 the center's) is.</summary>
    public Vector3 At(float progress)
    {
        var u = MathUtils.EaseInQuad(progress);
        var (sin, cos) = MathF.SinCos(Angle + Turns * MathF.Tau * u);
        var radius = MathUtils.Lerp(FromRadius, ToRadius, u);
        return Center + new Vector3(cos * radius, MathUtils.Lerp(FromHeight, ToHeight, u), sin * radius);
    }
}
