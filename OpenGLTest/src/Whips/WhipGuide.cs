using System;
using System.Numerics;

namespace VoxelEngine.Whips;

/// <summary>Where a whip is held and which way its holder faces, in the world: the fist, the end of the handle the lash
/// leaves from and the unit way the handle points, the body's unit horizontal facing, the eye, and how
/// far (0 to 1) it is seen in first person.</summary>
public readonly record struct WhipHold(Vector3 Fist, Vector3 Root, Vector3 HandleWay, Vector3 Facing, Vector3 Eye,
    float FirstPerson)
{
    /// <summary>The unit way to the holder's right.</summary>
    public Vector3 Right => Vector3.Cross(Facing, Vector3.UnitY);
}

/// <summary>
/// The curves a whip's lash is led along, GL-free pure functions of the pose's clock (<see cref="WhipPose"/>): a few loops
/// hanging from the fist with a loose tail while it is carried; trailing the handle round the right side to behind through
/// the wind-up, each point pointing where the handle's way was a moment before; a bend that travels from the handle to the
/// tip as the lash goes, the part before it already straight and the part beyond it still pointing back, so the tip comes
/// over last and fastest and lies on the lash's end at the crack; then a line that sags and is gathered back into the hand,
/// the tip last. <see cref="WhipChain"/> gives it weight.
/// </summary>
internal static class WhipGuide
{
    // Which way the lash leaves through the wind-up: to the right, up and ahead, at shares of it. The last is the strain
    // of a full hold, the lash sinking under its own weight
    private static readonly (float At, Vector3 Way)[] Ways =
    [
        (0f, new Vector3(0.15f, -1f, 0.15f)),
        (0.28f, new Vector3(0.75f, -0.6f, 0.45f)),
        (0.52f, new Vector3(1f, 0f, -0.15f)),
        (0.78f, new Vector3(0.65f, 0.4f, -0.75f)),
        (1f, new Vector3(0.35f, 0.05f, -1f)),
        (1.4f, new Vector3(0.3f, -0.3f, -1f)),
    ];

    // The handle's own way fades out of the lash over this share of it
    private const float HandleShare = 0.07f;

    // The lash rolls over the right shoulder rather than over the head
    private const float RollAside = 0.55f;

    // A lash cracked at something near bows out by a share of the distance, up to its slack
    private const float NearBow = 0.3f;

    // How the straight lash shivers after the crack
    private const float ShiverBlocks = 0.16f, ShiverFade = 9f;

    /// <summary>Fills <paramref name="points"/> (one more than the whip's segments, the handle's end first) with where the
    /// lash of <paramref name="whip"/> is led in <paramref name="pose"/>; <paramref name="end"/> is where the tip of the lash
    /// in flight, or the last one, ends.</summary>
    public static void Fill(WhipPose pose, WhipProfile whip, in WhipHold hold, Vector3 end, Span<Vector3> points)
    {
        var last = points.Length - 1;
        Span<Vector3> other = stackalloc Vector3[points.Length];
        // The tip's own model lies past the last point, and its point is what reaches the end
        var whole = end - hold.Root;
        end -= Unit(whole, hold.Facing) * MathF.Min(whip.TipLength, whole.Length() * 0.5f);
        switch (pose.Phase)
        {
            case WhipPhase.Raised:
                Trail(pose.WindupShare, pose.Seconds, whip, hold, points);
                var out_ = MathUtils.SmoothStep(pose.WindupShare / 0.3f);
                if (out_ >= 1f) break;
                Coil(hold, other);
                Blend(other, points, out_);
                break;
            case WhipPhase.Lashing:
                var x = pose.Seconds / WhipConfig.LashSeconds;
                Roll(x, whip, hold, end, points);
                var rolling = MathUtils.SmoothStep(x / 0.4f);
                if (rolling >= 1f) break;
                Trail(1.4f, 0f, whip, hold, other);
                Blend(other, points, rolling);
                break;
            case WhipPhase.Returning:
                Gather(pose.Seconds, whip, hold, end, points, other);
                break;
            default:
                Coil(hold, points);
                break;
        }
        points[0] = hold.Root;
        if (pose.Phase == WhipPhase.Lashing && pose.Seconds >= WhipConfig.LashSeconds) points[last] = end;
    }

    // The loops of a coiled lash in the fist, hung in a plane turned a little out from the body, and its loose tail. The
    // fist is below a first-person view, so there smaller loops hang from the handle's upper end, turned to the eye
    private static void Coil(in WhipHold hold, Span<Vector3> points)
    {
        var last = points.Length - 1;
        var near = hold.FirstPerson;
        var across = Vector3.Normalize(Vector3.Lerp(hold.Facing * 0.8f + hold.Right * 0.6f,
            hold.Facing * 0.35f + hold.Right * 0.94f, near));
        var top = Vector3.Lerp(hold.Fist, hold.Root - hold.HandleWay * WhipConfig.NearCoilDrop
                                          + hold.Facing * WhipConfig.NearCoilAhead
                                          - hold.Right * WhipConfig.NearCoilInward, near);
        var shrink = MathUtils.Lerp(WhipConfig.CoilShrink, WhipConfig.NearCoilShrink, near);
        var width = MathUtils.Lerp(WhipConfig.CoilHalfWidth, WhipConfig.NearCoilHalfWidth, near);
        var height = MathUtils.Lerp(WhipConfig.CoilHalfHeight, WhipConfig.NearCoilHalfHeight, near);
        var side = Vector3.Cross(across, Vector3.UnitY);
        for (var i = 0; i <= last; i++)
        {
            var s = i / (float)last;
            var looped = MathF.Min(1f, s / (1f - WhipConfig.CoilTailShare));
            var turn = looped * WhipConfig.CoilLoops * MathF.Tau;
            var size = 1f - shrink * looped;
            var at = top + side * (0.055f * (looped - 0.5f))
                     + across * (MathF.Sin(turn) * width * size)
                     + Vector3.UnitY * ((MathF.Cos(turn) - 1f) * height * size);
            if (looped >= 1f)
            {
                var loose = (s - (1f - WhipConfig.CoilTailShare)) / WhipConfig.CoilTailShare;
                at += -Vector3.UnitY * (loose * WhipConfig.CoilTailDrop)
                      + across * (MathF.Sin(loose * 4.2f) * 0.05f) + side * (0.05f * loose);
            }
            points[i] = Vector3.Lerp(hold.Root, at, MathUtils.SmoothStep(s / 0.09f));
        }
    }

    // The lash trailing the handle: each point leaves the one before it the way the handle went a little earlier
    private static void Trail(float windup, float seconds, WhipProfile whip, in WhipHold hold, Span<Vector3> points)
    {
        var last = points.Length - 1;
        var drawn = whip.Range * MathUtils.Lerp(WhipConfig.TrailStartShare, WhipConfig.TrailShare, MathUtils.SmoothStep(windup));
        var step = drawn / last;
        points[0] = hold.Root;
        for (var i = 1; i <= last; i++)
        {
            var s = i / (float)last;
            var way = WayAt(windup - WhipConfig.TrailLag * s, hold);
            // Held up, the lash swims: a slow wave runs down it, wider toward the tip
            var swim = MathUtils.SmoothStep(windup) * s * 0.5f;
            way += (hold.Right * MathF.Sin(seconds * 5f - s * 7f) + Vector3.UnitY * (0.6f * MathF.Sin(seconds * 6.3f - s * 5f))) * swim;
            way = Vector3.Lerp(way, hold.HandleWay, MathF.Exp(-s / HandleShare));
            points[i] = points[i - 1] + Unit(way, hold.Facing) * step;
        }
    }

    private static Vector3 WayAt(float share, in WhipHold hold)
    {
        var k = 0;
        while (k < Ways.Length - 2 && share > Ways[k + 1].At) k++;
        var way = Vector3.Lerp(Ways[k].Way, Ways[k + 1].Way, MathUtils.InverseLerp(Ways[k].At, Ways[k + 1].At, share));
        return Unit(hold.Right * way.X + Vector3.UnitY * way.Y + hold.Facing * way.Z, hold.Facing);
    }

    // The bend rolling out: x runs 0..1 to the crack
    private static void Roll(float x, WhipProfile whip, in WhipHold hold, Vector3 end, Span<Vector3> points)
    {
        var last = points.Length - 1;
        var (way, up, distance) = LineTo(hold, end);
        var step = distance / last;
        var shown = MathUtils.Clamp01(x);
        // The bend quickens as it runs out of lash to carry
        var bend = MathUtils.Lerp(-WhipConfig.RollWidth, 1f, MathF.Pow(shown, 1.35f));
        var bow = BowOf(whip, distance);
        points[0] = hold.Root;
        var at = hold.Root;
        for (var i = 1; i <= last; i++)
        {
            var s = (i - 0.5f) / last;
            var angle = WhipConfig.RollBack * MathUtils.SmoothStep((s - bend) / WhipConfig.RollWidth)
                        * (1f - MathUtils.SmoothStep((shown - 0.9f) / 0.1f));
            at += (way * MathF.Cos(angle) + up * MathF.Sin(angle)) * step;
            points[i] = at + up * (MathF.Sin(MathF.PI * i / last) * bow * shown);
        }
    }

    // After the crack: straight and shivering, then sagging, then drawn back into the coil from the handle on
    private static void Gather(float seconds, WhipProfile whip, in WhipHold hold, Vector3 end, Span<Vector3> points,
        Span<Vector3> coil)
    {
        var last = points.Length - 1;
        var (_, up, distance) = LineTo(hold, end);
        var bow = BowOf(whip, distance);
        Coil(hold, coil);
        var x = seconds / WhipConfig.GatherSeconds;
        var fall = MathF.Min(1.6f, 9f * seconds * seconds);
        var shiver = ShiverBlocks * MathF.Exp(-ShiverFade * seconds) * MathUtils.SmoothStep(seconds / 0.03f);
        for (var i = 0; i <= last; i++)
        {
            var s = i / (float)last;
            var arch = MathF.Sin(MathF.PI * s);
            var line = Vector3.Lerp(hold.Root, end, s)
                       + up * (arch * bow * (1f - MathUtils.SmoothStep(x * 2f)) + shiver * s * MathF.Sin(s * 15f - seconds * 70f))
                       - Vector3.UnitY * (fall * (0.35f * arch + 0.65f * s));
            points[i] = Vector3.Lerp(line, coil[i], MathUtils.SmoothStep(x * 1.6f - 0.15f - 0.45f * s));
        }
    }

    // How far a lash cracked nearer than it is long bows out, in blocks
    private static float BowOf(WhipProfile whip, float distance) =>
        MathF.Min(NearBow * distance, 0.25f * MathF.Max(0f, whip.Range * 0.8f - distance));

    // The way to the end, the way the bend rolls over on (up, and aside over the right shoulder), and how far it is
    private static (Vector3 Way, Vector3 Up, float Distance) LineTo(in WhipHold hold, Vector3 end)
    {
        var to = end - hold.Root;
        var distance = to.Length();
        var way = Unit(to, hold.Facing);
        var up = Vector3.UnitY + hold.Right * RollAside;
        // Straight up or down it rolls over forward
        if (MathF.Abs(way.Y) > 0.85f) up = hold.Facing * -MathF.Sign(way.Y) + hold.Right * RollAside;
        return (way, Unit(up - way * Vector3.Dot(up, way), hold.Right), distance);
    }

    private static void Blend(ReadOnlySpan<Vector3> from, Span<Vector3> points, float share)
    {
        for (var i = 0; i < points.Length; i++) points[i] = Vector3.Lerp(from[i], points[i], share);
    }

    private static Vector3 Unit(Vector3 way, Vector3 fallback) =>
        way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : fallback;
}
