namespace VoxelEngine.Config;

/// <summary>Tuning of the bubbles that swell out of open lava and pop (<c>src/Particles/LavaBubbles/</c>). Cosmetic.</summary>
public static class LavaBubbleConfig
{
    // --- Where and how often (LavaBubbleSystem) ---
    /// <summary>How far from the eye bubbles rise, in blocks.</summary>
    public const float Range = 28f;
    /// <summary>Bubbles tried each second per open lava cell in range, and the most tried however big the lake.</summary>
    public const float PerCellPerSecond = 0.03f;
    public const float MostPerSecond = 28f;
    /// <summary>The most bubbles and flung drops alive at once.</summary>
    public const int MaxBubbles = 96;
    public const int MaxDrops = 64;
    /// <summary>Seconds between two looks at which chunks near the eye hold open lava.</summary>
    public const float ScanSeconds = 0.5f;
    /// <summary>The chance that a bubble brings smaller ones up beside it, and the most of them.</summary>
    public const float ClusterChance = 0.35f;
    public const int ClusterMost = 3;

    // --- One bubble's life (LavaBubble) ---
    /// <summary>Radius in blocks, least to most; small ones are far more common.</summary>
    public const float LeastRadius = 0.15f;
    public const float MostRadius = 0.6f;
    /// <summary>Seconds the smallest and the biggest take to swell; each varies by <see cref="PaceSpread"/> either way.</summary>
    public const float LeastSwellSeconds = 0.7f;
    public const float MostSwellSeconds = 2.4f;
    public const float PaceSpread = 0.3f;
    /// <summary>Seconds a full bubble strains before it bursts, least to most.</summary>
    public const float LeastStrainSeconds = 0.15f;
    public const float MostStrainSeconds = 0.8f;
    /// <summary>Seconds the skin tears open in, and the ring it leaves runs out in.</summary>
    public const float BurstSeconds = 0.3f;
    public const float RingSeconds = 0.75f;
    /// <summary>A full bubble's height over its radius, and how much of it the strain adds.</summary>
    public const float Height = 0.82f;
    public const float StrainStretch = 0.3f;
    /// <summary>How far out the ring runs, in the bubble's radii.</summary>
    public const float RingReach = 1.8f;

    // --- The drops a burst flings ---
    /// <summary>The least radius that flings any, the most drops of the biggest, and their radius in blocks.</summary>
    public const float DropLeastRadius = 0.2f;
    public const int DropsMost = 6;
    public const float DropLeastSize = 0.022f;
    public const float DropMostSize = 0.05f;
    /// <summary>Their speed up and out, in blocks a second, and their fall, in blocks per second squared.</summary>
    public const float DropRise = 2.6f;
    public const float DropSpread = 0.9f;
    public const float DropGravity = 9f;

    // --- The pop's sound ---
    /// <summary>How far a pop is heard, the shortest time between two, and the loudness of the smallest and the biggest.</summary>
    public const float SoundRange = 14f;
    public const float SoundGapSeconds = 0.3f;
    public const float LeastVolume = 0.12f;
    public const float MostVolume = 0.4f;
}
