using System;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>A gap through a desert hollow's raised rim: a ray from the middle, the half width of its level bottom and the share of
/// the range's height left in it.</summary>
internal readonly struct HollowPass(float angle, float half, float low)
{
    private readonly float _cos = MathF.Cos(angle), _sin = MathF.Sin(angle);

    /// <summary>The share of its height the range keeps at offset (dx, dz) from the middle.</summary>
    internal float ShareAt(float dx, float dz)
    {
        if (dx * _cos + dz * _sin <= 0f) return 1f;
        var side = MathF.Abs(dz * _cos - dx * _sin);
        return MathUtils.Lerp(low, 1f, MathUtils.SmoothStep(half, half + DesertHollowConfig.PassSlope, side));
    }
}
