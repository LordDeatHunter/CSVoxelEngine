namespace VoxelEngine.Config;

/// <summary>The foam where falling or flowing water meets flat water (<c>Particles/Foam/WaterFoam</c>). The puffs' own look is
/// <c>data/particles/foam_puff.json</c> and <c>foam_cluster.json</c>.</summary>
public static class WaterFoamConfig
{
    /// <summary>Live puffs at once; the oldest gives way. No more than <c>SpellSpriteRenderer</c> draws (768).</summary>
    public const int MaxPuffs = 640;
    /// <summary>Puffs a second over every foot together; past it each foot takes its share.</summary>
    public const float MaxPerSecond = 520f;
    /// <summary>Blocks of foot edge that foam at once, nearest chunks first, and how far off they still do.</summary>
    public const int MaxEdges = 256;
    public const float Radius = 112f;
    /// <summary>Seconds between two looks for the feet in reach.</summary>
    public const float GatherSeconds = 0.4f;
    /// <summary>From here out to <see cref="Radius"/> the puffs get fewer and larger.</summary>
    public const float NearDistance = 20f;
    public const float FarRate = 0.3f;
    public const float FarSize = 1.8f;

    /// <summary>The drop in blocks that foams the hardest. Each pair below is a stream that only runs out, then such a fall.</summary>
    public const int FullDrop = 16;
    /// <summary>The power the share of the full drop is raised to: under 1, so a middling fall already foams well.</summary>
    public const float ForceCurve = 0.7f;
    public const float LeastPerSecond = 4f;
    public const float MostPerSecond = 46f;
    public const float LeastSpeed = 0.5f;
    public const float MostSpeed = 6.5f;
    public const float LeastLift = 0.1f;
    public const float MostLift = 2.2f;
    public const float LeastSize = 0.5f;
    public const float MostSize = 1.15f;

    /// <summary>How far before the foot and over the surface a puff starts at most, in blocks.</summary>
    public const float StartOut = 0.3f;
    public const float StartHeight = 0.08f;
    /// <summary>The share of the fluid's own color in its foam, 0 white to 1 the pure hue.</summary>
    public const float FluidTint = 0.28f;
    /// <summary>How bright the foam on water that glows by itself is at least.</summary>
    public const float GlowBrightness = 0.9f;
    /// <summary>The share of the puffs that are a whole clump.</summary>
    public const float ClusterShare = 0.4f;
}
