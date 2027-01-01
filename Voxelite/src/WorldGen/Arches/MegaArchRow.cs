using System;

namespace VoxelEngine.WorldGen.Arches;

/// <summary>
/// A mega arch's row along its axis (<see cref="MegaArch"/>): where each leg stands along the axis, how far the roof's
/// center line wanders off the straight axis at each leg, how far the deck's seat lifts or drops over each leg and how
/// the whole deck slopes, and each span's rise and soffit curve. Between two legs the wander and the lift ease along a
/// smoothstep, so the deck bends in S-curves and steps up or down; past the end legs they hold. A pure value.
/// </summary>
internal sealed class MegaArchRow
{
    /// <summary>Each leg's position along the axis, ascending.</summary>
    internal readonly float[] U;

    // The roof's center line off the axis, how far the underside stays down over each leg along the axis, the deck's
    // lift over each leg, the slope along the axis, and each span's rise and soffit power
    private readonly float[] _line, _half, _lift, _spanRise, _spanPower;
    private readonly float _tilt;

    internal MegaArchRow(float[] u, float[] line, float[] half, float[] lift, float tilt, float[] spanRise,
        float[] spanPower)
    {
        (U, _line, _half, _lift, _tilt, _spanRise, _spanPower) = (u, line, half, lift, tilt, spanRise, spanPower);
    }

    /// <summary>How many spans (openings between two legs) the row has.</summary>
    internal int Spans => U.Length - 1;

    /// <summary>The middle of span <paramref name="k"/> along the axis.</summary>
    internal float MidU(int k) => (U[k] + U[k + 1]) * 0.5f;

    /// <summary>Span <paramref name="k"/>'s rise from the springing to its crown.</summary>
    internal float SpanRise(int k) => _spanRise[k];

    /// <summary>The roof's center line's offset across the axis at <paramref name="u"/>.</summary>
    internal float LineAt(float u) => Ease(_line, u);

    /// <summary>The deck's lift at <paramref name="u"/>: the legs' seats eased between them, plus the slope.</summary>
    internal float LiftAt(float u) => Ease(_lift, u) + _tilt * u;

    /// <summary>The largest lift anywhere on the row (the deck's highest point over its base).</summary>
    internal float MaxLift(float minU, float maxU)
    {
        var max = MathF.Max(LiftAt(minU), LiftAt(maxU));
        foreach (var u in U) max = MathF.Max(max, LiftAt(u));
        return max;
    }

    /// <summary>
    /// How far the underside vaults over its springing at <paramref name="u"/>: 0 over a leg's seat and past the end
    /// legs, rising as <c>sin^p</c> between two legs' seats to the span's rise.
    /// </summary>
    internal float VaultAt(float u)
    {
        var last = U.Length - 1;
        if (u <= U[0] || u >= U[last]) return 0f;
        var k = 0;
        while (u > U[k + 1]) k++;
        var from = U[k] + _half[k];
        var to = U[k + 1] - _half[k + 1];
        if (u <= from || u >= to) return 0f;
        var t = (u - from) / (to - from);
        return _spanRise[k] * MathF.Pow(MathF.Sin(MathF.PI * t), _spanPower[k]);
    }

    // A per-leg value eased between the legs along a smoothstep, held past the ends
    private float Ease(float[] values, float u)
    {
        var last = U.Length - 1;
        if (u <= U[0]) return values[0];
        if (u >= U[last]) return values[last];
        var k = 0;
        while (u > U[k + 1]) k++;
        var t = MathUtils.SmoothStep(0f, 1f, (u - U[k]) / (U[k + 1] - U[k]));
        return MathUtils.LerpUnclamped(values[k], values[k + 1], t);
    }
}
