using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// The life in the worm's body (GL-free, cosmetic): the waves of muscle that run down it from the head, slow breaths at rest
/// and fast heaves while it swims, the lump of sand that climbs its throat before it spits, the ripple that runs both ways
/// from a blow, how far its petals and its inner teeth stand open, and how it falls in on itself as it dies. Read off the
/// phase and its clock alone, so the server's worm and a client's mirror look alike.
/// </summary>
internal sealed class SandwormPulse
{
    // How far the waves have run, in segments
    private float _run;
    private float _effort;
    private float _throat = -1f;

    /// <summary>How far the petals are folded back, 0 (a shut bud) to 1.</summary>
    public float Petals { get; private set; } = SandwormConfig.PetalRest;

    /// <summary>Radial scale of the inner tooth ring.</summary>
    public float Mouth { get; private set; } = SandwormConfig.MouthRestScale;

    /// <summary>One frame of a worm in <paramref name="stance"/> whose head moves at <paramref name="speed"/>;
    /// <paramref name="deathProgress"/> is 0 while it lives.</summary>
    public void Step(in SandwormStance stance, float speed, float deathProgress, float deltaTime)
    {
        var working = MathUtils.Clamp01(speed / SandwormConfig.WaveFullSpeed);
        _effort = MathUtils.Damp(_effort, working, SandwormConfig.WaveEaseRate, deltaTime);
        _run += MathUtils.Lerp(SandwormConfig.WaveRestSpeed, SandwormConfig.WaveSpeed, _effort) * deltaTime;
        var open = deathProgress > 0f ? GapeOfDeath(deathProgress) : GapeOf(stance);
        Petals = MathUtils.Damp(Petals, open, SandwormConfig.PetalEaseRate, deltaTime);
        Mouth = MathUtils.Damp(Mouth, MathUtils.Lerp(SandwormConfig.MouthRestScale, 1f, open), SandwormConfig.MouthEaseRate, deltaTime);
        _throat = deathProgress > 0f ? -1f : ThroatOf(stance);
    }

    /// <summary>The girth of segment <paramref name="index"/> against its own at rest, for a worm last struck on
    /// <paramref name="struck"/> <paramref name="sinceStruck"/> seconds ago.</summary>
    public float Girth(int index, int struck, float sinceStruck)
    {
        var depth = MathUtils.Lerp(SandwormConfig.WaveRestDepth, SandwormConfig.WaveDepth, _effort);
        // The stiff head hardly takes part
        if (index == 0) depth *= 0.3f;
        var girth = 1f + depth * MathF.Sin(MathF.Tau * (_run - index) / SandwormConfig.WaveSegments);
        if (_throat >= 0f) girth += SandwormConfig.ThroatDepth * Bump(index - _throat);
        if (sinceStruck >= SandwormConfig.FlinchSeconds) return girth;
        var front = sinceStruck * SandwormConfig.FlinchSpeed;
        return girth + SandwormConfig.FlinchDepth * (1f - sinceStruck / SandwormConfig.FlinchSeconds) * Bump(Math.Abs(index - struck) - front);
    }

    /// <summary>How far segment <paramref name="index"/> of a dying worm has fallen in on itself, 0..1: the tail first, the
    /// head last, all of them by the end.</summary>
    public static float Collapse(int index, float deathProgress)
    {
        var turn = (SandwormConfig.SegmentCount - 1 - index) / (float)SandwormConfig.SegmentCount;
        var start = MathUtils.Lerp(SandwormConfig.CollapseStart, 1f - SandwormConfig.CollapseShare, turn);
        return MathUtils.SmoothStep(start, start + SandwormConfig.CollapseShare, deathProgress);
    }

    /// <summary>The scale a segment fallen in by <paramref name="collapse"/> is drawn at: flat and a little wider.</summary>
    public static Vector3 Slump(float collapse) => new(1f + 0.2f * collapse, 1f - 0.8f * collapse, 1f);

    private static float Bump(float distance) => MathF.Exp(-distance * distance);

    // How far the petals want to be open
    private static float GapeOf(in SandwormStance stance) => stance.Phase switch
    {
        SandwormPhase.Breach or SandwormPhase.Air or SandwormPhase.Dash => 1f,
        SandwormPhase.Leap => stance.Seconds < SandwormConfig.LeapWindupSeconds ? 0f : 1f,
        // Shut while it drums, then wide and trembling as it roars
        SandwormPhase.Call => stance.Seconds < SandwormConfig.CallRoarSeconds
            ? 0f
            : 0.93f + 0.07f * MathF.Sin(stance.Seconds * MathF.Tau * SandwormConfig.RoarTrembleHertz),
        SandwormPhase.Spit => stance.Seconds < SandwormConfig.SpitWindupSeconds ? 0f : 0.65f,
        SandwormPhase.Quicksand => stance.Seconds < SandwormConfig.QuicksandWindupSeconds ? 0f : 0.8f,
        SandwormPhase.Coil => 0.4f,
        _ => SandwormConfig.PetalRest,
    };

    // A last roar, then they hang half open
    private static float GapeOfDeath(float progress) => progress < SandwormConfig.DeathFallStart ? 1f : 0.35f;

    // The segment the lump of sand has climbed to on its way out, negative for none
    private static float ThroatOf(in SandwormStance stance)
    {
        var windup = stance.Phase switch
        {
            SandwormPhase.Spit => SandwormConfig.SpitWindupSeconds,
            SandwormPhase.Quicksand => SandwormConfig.QuicksandWindupSeconds,
            _ => 0f,
        };
        return stance.Seconds >= windup ? -1f : SandwormConfig.ThroatFrom * (1f - stance.Seconds / windup);
    }
}
