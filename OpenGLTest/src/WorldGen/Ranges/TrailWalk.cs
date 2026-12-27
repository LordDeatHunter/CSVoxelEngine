using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>A point of a <see cref="TrailWalk"/> on the smooth face: the direction and the steepness of the way up there, and
/// the trail's height.</summary>
internal readonly record struct TrailStride(float X, float Z, float UpX, float UpZ, float Slope, float Y);

/// <summary>
/// The walk a trail is laid out along: from the foot of a range's smooth face (<see cref="CraggyRanges.SmoothRise"/>) round
/// its contour, climbing at each leg's grade, to a goal near the top. A leg ends where the face does, at a river's gap or a
/// saddle lower than the trail, or sooner, and the next one doubles back over it from a spot gentle enough for a switchback;
/// where that leads nowhere the walk goes back and turns elsewhere. Pure in the body and the hash.
/// </summary>
internal sealed class TrailWalk(CraggyRangeSite body, ulong hash, float goal)
{
    /// <summary>Blocks between two strides.</summary>
    internal const float Step = 2f;

    // Strides before a hash is given up, turning spots tried on one leg and legs in one trail
    private const int Budget = 5000;
    private const int TurnsTried = 4;
    private const int MaxLegs = 9;

    private int _budget = Budget;

    internal List<TrailStride> Strides { get; } = new(700);

    /// <summary>The last stride of every leg but the top one.</summary>
    internal List<int> Turns { get; } = [];

    /// <summary>What the round of a switchback climbs.</summary>
    internal const float TurnClimb = MathF.PI * TrailRangeConfig.TurnRadius * TrailRangeConfig.MinGrade;

    /// <summary>How long (blocks) two legs take to part from a switchback on a face of this slope.</summary>
    internal static float EaseOf(float slope) => TrailRangeConfig.TurnEasePerSlope * Math.Clamp(slope, 1f, 3.2f);

    /// <summary>Walks to the goal; false when this hash's walk does not get there.</summary>
    internal bool Run()
    {
        var along = body.HalfLength * (1.7f * SplitMix64.Unit(hash, 1) - 0.85f);
        var side = SplitMix64.Unit(hash, 2) < 0.5f ? -1f : 1f;
        for (var aside = body.Width * 1.5f; aside > body.Width * 0.4f; aside -= 1.5f)
        {
            // The foot, where the range's own ground begins
            var (x, z) = body.CrestPoint(along, side * aside);
            if (CraggyRanges.SmoothRise(body, x, z, out _) < TrailRangeConfig.StartRise) continue;
            return IsOpen(x, z) && Leg(x, z, SurfaceAt(x, z, out _), SplitMix64.Unit(hash, 3) < 0.5f ? -1f : 1f, 0f);
        }
        return false;
    }

    private float SurfaceAt(float x, float z, out CraggySpot spot) =>
        CraggyRanges.SmoothRise(body, x, z, out spot) + body.BaseAt(spot.Along);

    // One leg from (x, z, y), the flank's way up on its left or right, and every leg over it
    private bool Leg(float x, float z, float y, float way, float easeBefore)
    {
        var leg = Turns.Count;
        var first = Strides.Count;
        if (Follow(x, z, y, way, leg)) return true;
        if (leg >= MaxLegs) return false;

        var end = Strides.Count - 1;
        var walked = Strides.GetRange(first, Strides.Count - first);
        for (var t = 0; t < TurnsTried; t++)
        {
            // The first toward the leg's end, the others farther and farther back
            var share = 0.25f * (t + SplitMix64.Unit(hash, 30 + leg));
            var at = first + (int)((1f - 0.8f * share) * (end - first));
            while (at > first && !Turnable(at, first, easeBefore)) at--;
            if (at <= first) continue;
            Strides.RemoveRange(at + 1, Strides.Count - at - 1);
            if (TurnAt(at, way)) return true;
            if (_budget <= 0) return false;
            // The next leg has written over this one's end
            Strides.RemoveRange(first, Strides.Count - first);
            Strides.AddRange(walked);
        }
        return false;
    }

    // Whether a switchback fits at a stride: gentle enough a face, and a leg long enough to part from the one under it
    private bool Turnable(int at, int first, float easeBefore)
    {
        var slope = Strides[at].Slope;
        return slope <= TrailRangeConfig.TurnMaxSlope
               && (at - first) * Step >= MathF.Max(TrailRangeConfig.MinLeg, easeBefore + EaseOf(slope));
    }

    private bool TurnAt(int at, float way)
    {
        var turn = Strides[at];
        var (x, z, y) = (turn.X, turn.Z, turn.Y + TurnClimb);
        if (!TrySettle(ref x, ref z, turn, y)) return false;
        Turns.Add(at);
        if (Leg(x, z, y, -way, EaseOf(turn.Slope))) return true;
        Turns.RemoveAt(Turns.Count - 1);
        return false;
    }

    // Walks a leg as far as the face carries it; true at the goal
    private bool Follow(float x, float z, float y, float way, int leg)
    {
        var grade = MathUtils.Lerp(TrailRangeConfig.MinGrade, TrailRangeConfig.MaxGrade, SplitMix64.Unit(hash, 10 + leg));
        var (upX, upZ) = (0f, 0f);
        for (var step = 0; step * Step < TrailRangeConfig.MaxLeg && _budget-- > 0; step++)
        {
            const float probe = 3f;
            var gx = (SurfaceAt(x + probe, z, out _) - SurfaceAt(x - probe, z, out _)) / (2f * probe);
            var gz = (SurfaceAt(x, z + probe, out _) - SurfaceAt(x, z - probe, out _)) / (2f * probe);
            var slope = MathF.Sqrt(gx * gx + gz * gz);
            if (slope < 0.05f) return false;
            // The way up turns slowly, so a dent in the face does not kink the trail
            var share = step == 0 ? 1f : 0.35f;
            upX = MathUtils.LerpUnclamped(upX, gx / slope, share);
            upZ = MathUtils.LerpUnclamped(upZ, gz / slope, share);
            var length = MathF.Sqrt(upX * upX + upZ * upZ);
            if (length < 0.2f) return false;
            var here = new TrailStride(x, z, upX /= length, upZ /= length, slope, y);
            Strides.Add(here);
            if (y >= goal && (step * Step >= TrailRangeConfig.MinLeg || leg == 0)) return true;

            (x, z, y) = (x - way * upZ * Step, z + way * upX * Step, y + grade * Step);
            if (!TrySettle(ref x, ref z, here, y) || (step & 3) == 0 && !IsOpen(x, z)) return false;
        }
        return false;
    }

    // Moves a point up or down the face onto height y; false where the face has no such height near
    private bool TrySettle(ref float x, ref float z, in TrailStride from, float y)
    {
        var steep = MathF.Max(from.Slope, 0.35f);
        for (var i = 0; i < 3; i++)
        {
            var move = Math.Clamp((y - SurfaceAt(x, z, out _)) / steep, -2.5f, 2.5f);
            x += from.UpX * move;
            z += from.UpZ * move;
        }
        var surface = SurfaceAt(x, z, out var spot);
        // Past a ridge's end its base line runs on over lower land: the trail keeps where the range itself stands
        return MathF.Abs(surface - y) < 2.5f && surface - body.BaseAt(spot.Along) > TrailRangeConfig.StartRise - 2f;
    }

    // Whether the range stands ungated round (x, z): no river's gap, shore or desert edge near
    private static bool IsOpen(float x, float z)
    {
        const float round = 11f;
        return IsWhole(x - round, z - round) && IsWhole(x + round, z - round) && IsWhole(x - round, z + round)
               && IsWhole(x + round, z + round);
    }

    private static bool IsWhole(float x, float z)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        var climate = new CraggyClimate(MathF.Max(ocean, BiomeClassifier.PreIslandOceanWeight(x, z)), desert,
            BiomeClassifier.WetlandWeight(x, z, ocean), biome);
        return CraggyRanges.Gate(x, z, climate) >= 1f;
    }
}
