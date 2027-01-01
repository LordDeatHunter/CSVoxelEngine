using System;
using VoxelEngine.Entities;

namespace VoxelEngine.Particles.Sprites;

/// <summary>
/// How much of a full draw's look a bow's shot has, by the draw it was let go at (<see cref="ThrownProjectile.Draw"/>):
/// everything grows with the draw, a shot barely drawn leaves almost nothing, and only a full draw has all of it. GL-free.
/// </summary>
/// <param name="Strength">0 (no trail at all) to 1 (a full draw), a little short of 1 right up to the full draw.</param>
internal readonly record struct ShotIntensity(float Strength)
{
    /// <summary>The intensity of a shot at <paramref name="draw"/> (0..1).</summary>
    internal static ShotIntensity Of(float draw) =>
        new(draw >= 1f ? 1f : ParticleConfig.ShotPartialMost * MathUtils.SmoothStep(draw));

    /// <summary>Blocks of path between two streaks.</summary>
    internal float StreakEvery => ParticleConfig.ShotStreakEvery / Density;

    /// <summary>Blocks of path between two curls.</summary>
    internal float CurlEvery => ParticleConfig.ShotCurlEvery / Density;

    /// <summary>Blocks of path one turn of the helix takes: longer as the curls thin out, so they never line up on one side.</summary>
    internal float CurlTurnBlocks => ParticleConfig.ShotCurlTurnBlocks / Density;

    /// <summary>The helix's width and how fast it opens, as a share of a full draw's.</summary>
    internal float Helix => From(ParticleConfig.ShotLeastHelix);

    /// <summary>The size of every piece, as a share of its kind's.</summary>
    internal float Size => From(ParticleConfig.ShotLeastSize);

    /// <summary>The opacity of every piece, as a share of its kind's.</summary>
    internal float Opacity => From(ParticleConfig.ShotLeastOpacity);

    /// <summary>The opacity of the release's ring, as a share of its kind's; 0 for a weak draw, which opens none.</summary>
    internal float Ring => MathUtils.SmoothStep(ParticleConfig.ShotRingFrom, 1f, Strength);

    /// <summary>How many chips its end throws.</summary>
    internal int Chips =>
        (int)MathF.Round(ParticleConfig.ShotBurstChips * MathUtils.InverseLerp(ParticleConfig.ShotRingFrom, 1f, Strength));

    private float Density => From(ParticleConfig.ShotLeastDensity);

    // Exactly 1 at full strength, which rounding could miss
    private float From(float least) => Strength >= 1f ? 1f : MathUtils.Lerp(least, 1f, Strength);
}
