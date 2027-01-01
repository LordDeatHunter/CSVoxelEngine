using System;

namespace VoxelEngine.Effects.Surfaces;

/// <summary>
/// GL-free twin of the hit forcefield in test-fragment.glsl (<c>ForcefieldHit</c>): what the tower's dome shows after the
/// altar's beam struck it. Rings of light run out from the hit and leave the film lit behind them; then it dissolves from the
/// hit outward, each honeycomb cell at its own moment (<see cref="GoneAt"/>), glowing up right before it goes. The
/// authoritative side asks the same rule which cells have nothing left to show (<see cref="IsCellGone"/>) and takes those
/// away, so no block is ever seen to vanish. Distances are blocks from the hit, <c>sinceHit</c> seconds after it, and
/// <c>reach</c> the farthest film's distance. The tuning is <see cref="TowerSceneConfig"/>'s, which <c>RenderManager</c>
/// uploads; the shape literals are written in both.
/// </summary>
public static class ForcefieldDissolve
{
    // The farthest a cell's film (and the neighbor's against it) is from the cell's middle
    private const float CellReach = 1f;

    /// <summary>How lit the film is at <paramref name="distance"/>: 0 before the first ring gets there, 1 behind it.</summary>
    public static float Charge(float distance, float sinceHit) =>
        MathUtils.SmoothStep(0f, 3f, sinceHit * TowerSceneConfig.RingSpeed - distance);

    /// <summary>The light of the rings at <paramref name="distance"/>, 0..1: a sharp crest with a tail behind it, fainter
    /// the farther out it has come.</summary>
    public static float Ring(float distance, float sinceHit, float reach)
    {
        var behind = sinceHit * TowerSceneConfig.RingSpeed - distance;
        if (behind <= 0f) return 0f;
        var phase = behind / TowerSceneConfig.RingSpacing;
        phase -= MathF.Floor(phase);
        var crest = MathUtils.SmoothStep(0f, 0.08f, phase) * (1f - MathUtils.SmoothStep(0.08f, 0.6f, phase));
        return crest * (1f - 0.6f * Math.Clamp(distance / reach, 0f, 1f));
    }

    /// <summary>How far the dissolve has come: at or below 0 not begun, 1 finished.</summary>
    public static float Progress(float sinceHit)
    {
        const float from = TowerSceneConfig.DissolveFromSeconds - TowerSceneConfig.HitSeconds;
        const float seconds = TowerSceneConfig.DissolveToSeconds - TowerSceneConfig.DissolveFromSeconds;
        return (sinceHit - from) / seconds;
    }

    /// <summary>The progress at which the film at <paramref name="distance"/> is gone; <paramref name="noise"/> (0..1) is
    /// its honeycomb cell's own.</summary>
    public static float GoneAt(float distance, float reach, float noise) =>
        MathUtils.Lerp(Math.Clamp(distance / reach, 0f, 1f), Math.Clamp(noise, 0f, 1f), TowerSceneConfig.DissolveNoiseShare);

    /// <summary>Whether the block whose middle is <paramref name="distance"/> from the hit has no film left on it, whatever
    /// its noise.</summary>
    public static bool IsCellGone(float distance, float reach, float sinceHit) =>
        Progress(sinceHit) >= GoneAt(distance + CellReach, reach, 1f);
}
