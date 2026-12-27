using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// The shape of the standing worm (GL-free): a column out of the sand over its root, bent over at the neck, that sways, rears
/// back, leans into its attacks, falls along a strip and draws in again. A function of the <see cref="SandwormStance"/>
/// alone: the brain drives the head to <see cref="Head"/>, the server's worm and a client's mirror lay the body under it by the
/// same numbers.
/// </summary>
internal static class SandwormColumn
{
    /// <summary>One pose: how high the head is, how steeply the first link goes down behind it (negative for a neck higher
    /// than the head), how much steeper each next one, how far the column leans to its side, and how fast the body follows a
    /// change of pose.</summary>
    private readonly record struct Pose(float Height, float Pitch, float Bend, float Sway, float Rate);

    /// <summary>Whether <paramref name="phase"/> is a beat of the stand.</summary>
    public static bool Holds(SandwormPhase phase) => phase >= SandwormPhase.Rise;

    /// <summary>Whether the plates of a worm in <paramref name="phase"/> stand open: from the moment the column is out of the
    /// sand.</summary>
    public static bool IsOpen(SandwormPhase phase, float seconds) =>
        Holds(phase) && (phase != SandwormPhase.Rise || seconds >= SandwormStandConfig.ChurnSeconds);

    /// <summary>Whether it cannot defend itself: dazed or reeling.</summary>
    public static bool IsHelpless(SandwormPhase phase) => phase is SandwormPhase.Dazed or SandwormPhase.Reel;

    /// <summary>The share of the way to its pose the body goes in <paramref name="deltaTime"/>.</summary>
    public static float Ease(in SandwormStance stance, float deltaTime) => 1f - MathF.Exp(-PoseOf(stance).Rate * deltaTime);

    /// <summary>Where the head wants to be.</summary>
    public static Vector3 Head(in SandwormStance stance)
    {
        Span<Vector3> body = stackalloc Vector3[SandwormConfig.SegmentCount];
        Collect(stance, body);
        return body[0];
    }

    /// <summary>Fills <paramref name="body"/> with where every segment wants to be, over the root
    /// (<see cref="SandwormStance.Point"/>) and facing <see cref="SandwormStance.Facing"/>.</summary>
    public static void Collect(in SandwormStance stance, Span<Vector3> body)
    {
        var pose = PoseOf(stance);
        var ahead = new Vector3(MathF.Sin(stance.Facing), 0f, MathF.Cos(stance.Facing));
        var side = new Vector3(ahead.Z, 0f, -ahead.X);
        // Back and down from the head, link by link, until the body goes straight down
        var (reach, height) = (0f, pose.Height);
        body[0] = new Vector3(0f, height, 0f);
        for (var i = 1; i < body.Length; i++)
        {
            var angle = MathUtils.ToRadians(MathF.Min(90f, pose.Pitch + (i - 1) * pose.Bend));
            reach += MathF.Cos(angle) * SandwormChain.LinkLength(i);
            height -= MathF.Sin(angle) * SandwormChain.LinkLength(i);
            body[i] = new Vector3(reach, height, 0f);
        }
        for (var i = 0; i < body.Length; i++)
        {
            var (back, up) = (body[i].X, body[i].Y);
            var lean = MathUtils.Clamp01(up / SandwormStandConfig.Height);
            body[i] = stance.Point + ahead * (reach - back) + side * (pose.Sway * lean * lean) + new Vector3(0f, up, 0f);
        }
    }

    private static Pose PoseOf(in SandwormStance stance)
    {
        var t = stance.Seconds;
        return stance.Phase switch
        {
            SandwormPhase.Rise => t < SandwormStandConfig.ChurnSeconds
                ? new Pose(-SandwormConfig.BurrowDepthBlocks, 84f, 6f, 0f, 4f)
                : new Pose(SandwormStandConfig.Height + 1f, 52f, 24f, 0f, 7f),
            SandwormPhase.Spew => t < SandwormStandConfig.SpewWindupSeconds
                ? new Pose(SandwormStandConfig.Height + 0.4f, 62f, 16f, Shiver(t, 0.12f), 4f)
                : new Pose(SandwormStandConfig.Height - 1f, -12f, 38f, 0.35f * Wave(t, 0.9f), 8f),
            SandwormPhase.Lob => LobPose(t),
            SandwormPhase.Brood => BroodPose(t),
            SandwormPhase.Bow => BowPose(t),
            SandwormPhase.Dazed => DazedPose(t),
            SandwormPhase.Reel => ReelPose(t),
            SandwormPhase.Sink => SinkPose(t),
            _ => new Pose(SandwormStandConfig.Height + 0.25f * Wave(t, 1.7f), 24f, 34f,
                SandwormStandConfig.SwayBlocks * Wave(t, SandwormStandConfig.SwaySeconds), 3.4f),
        };
    }

    // The mouth to the sky; it jerks down with every glob
    private static Pose LobPose(float t)
    {
        var thrown = t - SandwormStandConfig.LobWindupSeconds;
        var jerk = thrown < 0f || thrown >= SandwormStandConfig.LobGlobsEnraged * SandwormStandConfig.LobEverySeconds
            ? 0f
            : 1f - thrown % SandwormStandConfig.LobEverySeconds / SandwormStandConfig.LobEverySeconds;
        return new Pose(SandwormStandConfig.Height + 0.6f - 0.9f * jerk, 72f - 34f * jerk, 12f, 0f, thrown < 0f ? 4f : 13f);
    }

    // Gulp after gulp, then bent low, jerking with every scarab
    private static Pose BroodPose(float t)
    {
        var out_ = t - SandwormStandConfig.BroodWindupSeconds;
        if (out_ < 0f) return new Pose(SandwormStandConfig.Height + 0.55f * Wave(t, 0.43f), 48f, 22f, 0f, 9f);
        var jerk = out_ >= SandwormStandConfig.BroodScarabs * SandwormStandConfig.BroodEverySeconds
            ? 0f
            : 1f - out_ % SandwormStandConfig.BroodEverySeconds / SandwormStandConfig.BroodEverySeconds;
        return new Pose(5.2f - 0.8f * jerk, -16f - 10f * jerk, 38f, 0f, 11f);
    }

    // Up to its full height and a little back, then down faster and faster
    private static Pose BowPose(float t)
    {
        var fall = MathUtils.Clamp01((t - SandwormStandConfig.BowWindupSeconds) / SandwormStandConfig.BowFallSeconds);
        if (fall <= 0f) return new Pose(SandwormStandConfig.Height + 1.4f, 76f, 8f, Shiver(t, 0.08f), 3.6f);
        var down = fall * fall;
        return new Pose(MathUtils.Lerp(SandwormStandConfig.Height + 1.4f, LyingHeight, down), MathUtils.Lerp(76f, LyingPitch, down),
            MathUtils.Lerp(8f, LyingBend, down), 0f, 40f);
    }

    private const float LyingHeight = 0.7f;
    private const float LyingPitch = -14f;
    private const float LyingBend = 22f;

    // It bounces once, then lies there, its head rolling
    private static Pose DazedPose(float t)
    {
        var bounce = 0.9f * MathF.Abs(MathF.Sin(t * 9f)) * MathF.Exp(-t * 5f);
        return new Pose(LyingHeight + bounce + 0.12f * Wave(t, 1.3f), LyingPitch, LyingBend, 0.3f * Wave(t, 1.9f), 16f);
    }

    // Thrown back, then its head hangs and swings out
    private static Pose ReelPose(float t)
    {
        if (t < 0.45f) return new Pose(SandwormStandConfig.Height + 0.6f, 86f, 4f, 1.2f * Wave(t, 0.45f), 12f);
        return new Pose(3.4f, -30f, 38f, 2.2f * Wave(t, 1.1f) * MathF.Exp(-(t - 0.45f)), 5f);
    }

    private static Pose SinkPose(float t)
    {
        if (t < SandwormStandConfig.ShudderSeconds) return new Pose(SandwormStandConfig.Height - 0.6f, 70f, 14f, Shiver(t, 0.3f), 9f);
        var gone = MathUtils.Clamp01((t - SandwormStandConfig.ShudderSeconds) / (SandwormStandConfig.SinkSeconds - SandwormStandConfig.ShudderSeconds));
        return new Pose(MathUtils.Lerp(SandwormStandConfig.Height - 0.6f, -SandwormConfig.BurrowDepthBlocks, gone * gone), 86f, 4f, 0f, 16f);
    }

    private static float Wave(float seconds, float period) => MathF.Sin(seconds * MathF.Tau / period);

    private static float Shiver(float seconds, float reach) => reach * Wave(seconds, 0.13f);
}
