using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>The outline of a desert hollow's basin, before its scallops: longer than wide along <see cref="Heading"/>, with
/// bays and noses. A pure value of its hash.</summary>
internal readonly struct HollowRim
{
    private const int FarthestSamples = 72;

    private readonly float _radius, _long, _wide, _cos, _sin;
    private readonly LobedOutline _lobes;

    internal HollowRim(ulong hash, float radius)
    {
        _radius = radius;
        _long = MathUtils.Lerp(DesertHollowConfig.MinStretch, DesertHollowConfig.MaxStretch, SplitMix64.Unit(hash, 30));
        // Narrower as it is longer, so a stretched basin is no larger
        _wide = 1f / _long;
        Heading = SplitMix64.Unit(hash, 31) * MathF.Tau;
        (_sin, _cos) = MathF.SinCos(Heading);
        _lobes = new LobedOutline(hash, 20, DesertHollowConfig.Lobing);
        Farthest = 0f;
        for (var i = 0; i < FarthestSamples; i++) Farthest = MathF.Max(Farthest, At(i * MathF.Tau / FarthestSamples));
    }

    /// <summary>The direction the basin is longest in.</summary>
    internal float Heading { get; }

    /// <summary>The farthest the outline lies from the middle.</summary>
    internal float Farthest { get; }

    /// <summary>The most any outline of a nominal radius reaches out.</summary>
    internal static float FarthestOf(float radius) => radius * DesertHollowConfig.MaxStretch * (1f + DesertHollowConfig.Lobing);

    /// <summary>The outline's distance from the middle toward an angle.</summary>
    internal float At(float angle) => Toward(MathF.Cos(angle), MathF.Sin(angle), 1f);

    /// <summary>Blocks from offset (dx, dz) out to the outline, negative outside.</summary>
    internal float Inside(float dx, float dz)
    {
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        return distance < 1f ? _radius * _wide : Toward(dx, dz, distance) - distance;
    }

    private float Toward(float dx, float dz, float distance)
    {
        var (along, across) = ((dx * _cos + dz * _sin) / (distance * _long), (dz * _cos - dx * _sin) / (distance * _wide));
        return _radius * _lobes.Factor(dx, dz) / MathF.Sqrt(along * along + across * across);
    }
}
