using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// Grows a worm cloud: a chain of overlapping puffs along a path that bends gently from side to side and runs nearly
/// level, arches, or climbs and hangs down at one end. The puffs swell and thin along it and the ends taper or stay blunt.
/// Each puff's middle lies well inside the one before it, so the chain is one body.
/// </summary>
internal static class CloudWorm
{
    /// <summary>The distance between two puffs as a share of the thinner one's half thickness.</summary>
    private const float PuffStep = 0.9f;

    /// <summary>How much wider than high a puff is.</summary>
    private const float PuffWidth = 1.25f;

    /// <summary>How far a puff sits over or under the path at most, as a share of its half thickness: it breaks up the belly
    /// and the back of a level worm.</summary>
    private const float PuffJitter = 0.45f;

    /// <summary>
    /// Grows a worm rolled from <paramref name="hash"/> round the origin, <paramref name="length"/> blocks along its path and
    /// its puffs between <paramref name="minThickness"/> and <paramref name="maxThickness"/> thick.
    /// </summary>
    internal static PuffCloud Grow(float length, float minThickness, float maxThickness, ulong hash)
    {
        var rolls = new SplitMix64(hash);
        var thin = minThickness * 0.5f;
        var thick = MathUtils.Lerp(0.5f * (minThickness + maxThickness), maxThickness, rolls.NextFloat()) * 0.5f;
        // The end puffs reach past the path's ends
        length = MathF.Max(thick, length - 2f * thick * PuffWidth);
        var heading = rolls.NextFloat() * MathF.Tau;
        var bend = rolls.NextFloat(-1.6f, 1.6f);
        var sway = rolls.NextFloat(0.15f, 0.7f);
        var swayPhase = rolls.NextFloat() * MathF.Tau;
        var climb = Climb(rolls);
        var wave = rolls.NextFloat(0.05f, 0.2f);
        var wavePhase = rolls.NextFloat() * MathF.Tau;
        bool taperStart = rolls.NextFloat() < 0.6f, taperEnd = rolls.NextFloat() < 0.6f;

        var puffs = new List<CloudPuff>();
        float x = 0f, y = 0f, z = 0f, walked = 0f;
        while (true)
        {
            var t = walked / length;
            var end = MathF.Min(taperStart ? t : 1f, taperEnd ? 1f - t : 1f);
            var half = MathUtils.Lerp(thin, thick * rolls.NextFloat(0.72f, 1f), MathUtils.Clamp01(end * 4f));
            half = MathF.Max(thin, half);
            puffs.Add(new CloudPuff(x, y + half * rolls.NextFloat(-PuffJitter, PuffJitter), z, half * PuffWidth, half));

            var step = half * PuffStep;
            if (walked + step > length) return new PuffCloud(CloudForm.Worm, puffs.ToArray());
            walked += step;
            var way = heading + bend * t + sway * MathF.Sin(swayPhase + t * 7f);
            var slope = MathUtils.Lerp(climb.From, climb.To, t) + wave * MathF.Sin(wavePhase + t * 9f);
            var level = step / MathF.Sqrt(1f + slope * slope);
            x += MathF.Cos(way) * level;
            y += slope * level;
            z += MathF.Sin(way) * level;
        }
    }

    // The path's slope at its start and at its end: nearly level, an arch or a sag, or level with one end hanging or lifted
    private static (float From, float To) Climb(SplitMix64 rolls)
    {
        var kind = rolls.NextFloat();
        var steep = rolls.NextFloat(0.35f, 0.9f);
        if (kind < 0.35f) return (rolls.NextFloat(-0.12f, 0.12f), rolls.NextFloat(-0.12f, 0.12f));
        if (kind < 0.65f) return (steep, -steep * rolls.NextFloat(0.6f, 1.2f));
        return kind < 0.9f ? (0.1f, -1.3f * steep) : (-steep, steep);
    }
}
