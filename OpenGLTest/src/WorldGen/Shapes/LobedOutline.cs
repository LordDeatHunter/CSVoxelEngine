using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A ragged closed outline round a center, for the hashed rock forms (<c>KarstIslets</c>, <c>LiftedLand</c>): its
/// radius at heading θ is the nominal one times 1 + a2 cos(2θ + p2) + a3 cos(3θ + p3) + a5 cos(5θ + p5), the
/// amplitudes and phases rolled from a hash and the amplitudes scaled to sum to the lobing, so a form is elongated,
/// lobed or bitten instead of round, and each column's rim is pushed in or out by a hashed jitter, so the edge reads as
/// broken rock rather than a smooth curve. A pure value of its hash.
/// </summary>
internal readonly struct LobedOutline
{
    private readonly float _a2, _p2, _a3, _p3, _a5, _p5;

    /// <summary>
    /// The outline of <paramref name="hash"/>, reading <see cref="SplitMix64.Unit"/> indices
    /// <paramref name="firstIndex"/>..<paramref name="firstIndex"/> + 5, with lobes summing to
    /// <paramref name="lobing"/> (the farthest share of the radius the outline moves in or out).
    /// </summary>
    internal LobedOutline(ulong hash, int firstIndex, float lobing)
    {
        var w2 = 0.4f + SplitMix64.Unit(hash, firstIndex);
        var w3 = 0.2f + SplitMix64.Unit(hash, firstIndex + 1);
        var w5 = 0.1f + 0.5f * SplitMix64.Unit(hash, firstIndex + 2);
        var scale = lobing / (w2 + w3 + w5);
        _a2 = w2 * scale;
        _a3 = w3 * scale;
        _a5 = w5 * scale;
        _p2 = SplitMix64.Unit(hash, firstIndex + 3) * MathF.Tau;
        _p3 = SplitMix64.Unit(hash, firstIndex + 4) * MathF.Tau;
        _p5 = SplitMix64.Unit(hash, firstIndex + 5) * MathF.Tau;
    }

    /// <summary>The share of the nominal radius the outline reaches toward offset (<paramref name="dx"/>,
    /// <paramref name="dz"/>): between 1 - lobing and 1 + lobing.</summary>
    internal float Factor(float dx, float dz)
    {
        var angle = MathF.Atan2(dz, dx);
        return 1f + _a2 * MathF.Cos(2f * angle + _p2) + _a3 * MathF.Cos(3f * angle + _p3)
               + _a5 * MathF.Cos(5f * angle + _p5);
    }

    /// <summary>A column's rim jitter in -0.5..0.5 for <paramref name="salt"/>: the same for every form of that salt.</summary>
    internal static float Jitter(int x, int z, int salt) =>
        SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ salt), 0) - 0.5f;
}
