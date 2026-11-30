using System;

namespace VoxelEngine.Particles;

/// <summary>
/// How much a body of a given height bleeds and bursts, GL-free: the gore counts and sizes of
/// <see cref="JuiceConfig"/> are those of a body <see cref="JuiceConfig.GoreFullBodyHeight"/> tall or taller, and a
/// smaller one (a beetle, a mouse) sheds its share of them, so a critter leaves a speck where a goblin leaves a pool.
/// </summary>
public static class GoreAmount
{
    /// <summary>The share of the full gore a body <paramref name="bodyHeight"/> blocks tall sheds: its height over
    /// <see cref="JuiceConfig.GoreFullBodyHeight"/>, within <see cref="JuiceConfig.GoreMinScale"/>..1.</summary>
    public static float ShareOf(float bodyHeight) =>
        Math.Clamp(bodyHeight / JuiceConfig.GoreFullBodyHeight, JuiceConfig.GoreMinScale, 1f);

    /// <summary>How many of <paramref name="full"/> droplets (or chips) a body <paramref name="bodyHeight"/> tall
    /// sheds: its share of them, and always at least one.</summary>
    public static int Count(int full, float bodyHeight) =>
        Math.Max(1, (int)MathF.Round(full * ShareOf(bodyHeight)));

    /// <summary>The size of one droplet (or chip) of a body <paramref name="bodyHeight"/> tall, from the
    /// <paramref name="full"/> size: smaller by the square root of its share.</summary>
    public static float Size(float full, float bodyHeight) => full * MathF.Sqrt(ShareOf(bodyHeight));
}
