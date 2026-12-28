using System;
using System.Numerics;

namespace VoxelEngine.Particles.LavaBubbles;

/// <summary>
/// One bubble in the lava, GL-free: it swells out of the surface for <see cref="SwellSeconds"/>, strains taller for
/// <see cref="StrainSeconds"/>, bursts (<see cref="LavaBubbleConfig.BurstSeconds"/>) and leaves a ring that runs out
/// (<see cref="LavaBubbleConfig.RingSeconds"/>). <see cref="Base"/> is the still surface under its middle; the renderer
/// adds the lava's swell. A negative <see cref="Age"/> has not begun yet.
/// </summary>
internal struct LavaBubble
{
    public Vector3 Base;
    public float Radius;
    public float Seed;
    public float SwellSeconds;
    public float StrainSeconds;
    public float Age;

    /// <summary>When it bursts.</summary>
    public readonly float BurstAt => SwellSeconds + StrainSeconds;

    public readonly bool IsOver => Age >= BurstAt + LavaBubbleConfig.RingSeconds;

    /// <summary>Whether its dome stands (not yet begun and burst ones have none), and as what.</summary>
    public readonly bool TryDome(out LavaDome dome)
    {
        dome = default;
        var burst = (Age - BurstAt) / LavaBubbleConfig.BurstSeconds;
        if (Age <= 0f || burst >= 1f) return false;

        var swell = MathF.Min(Age / SwellSeconds, 1f);
        var strain = MathUtils.Clamp01((Age - SwellSeconds) / StrainSeconds);
        // Wide first, then up; it quivers a little as the gas pushes, more and more toward the end
        var wide = 1f - (1f - swell) * (1f - swell);
        var up = swell * swell * (3f - 2f * swell);
        var quiver = 0.035f * up * (1f + strain) * MathF.Sin(Age * 13f + Seed * 40f);
        var width = Radius * (0.4f + 0.6f * wide) * (1f - 0.05f * strain - quiver);
        var height = Radius * LavaBubbleConfig.Height * up * (1f + LavaBubbleConfig.StrainStretch * strain * strain + quiver);
        if (burst > 0f)
        {
            // The torn skin falls open and sinks back
            width *= 1f + 0.15f * burst;
            height *= 1f - 0.55f * burst * burst;
        }
        dome = new LavaDome(width, height, strain, MathF.Max(burst, 0f));
        return true;
    }

    /// <summary>Whether the ring its burst sends out still runs, how far out it is and how much of its time is gone.</summary>
    public readonly bool TryRing(out float radius, out float progress)
    {
        progress = (Age - BurstAt) / LavaBubbleConfig.RingSeconds;
        radius = Radius * MathUtils.Lerp(0.9f, LavaBubbleConfig.RingReach, 1f - (1f - progress) * (1f - progress));
        return progress is > 0f and < 1f;
    }
}

/// <summary>A bubble's dome at one moment: its half width and height in blocks, how hard its skin strains and how far it
/// has torn open (both 0..1).</summary>
internal readonly record struct LavaDome(float Width, float Height, float Strain, float Torn);

/// <summary>A drop of lava a burst flung, gone when it falls back to the surface it came from.</summary>
internal struct LavaDrop
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float Size;
    public float Seed;
    public float FloorY;
}
