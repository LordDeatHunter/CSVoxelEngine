namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the scythe's swing (<c>SwordSwing.ScytheReap</c>, <c>ReapSwing</c>): one wide sweep from the right
/// across to the left and a slow pull back. It hits about as hard as its metal's sword (the items' own
/// <c>entityDamage</c>) but far less often, and its harvest (<c>ScytheSweep</c>) is cut at the swing's impact,
/// halfway through the sweep.
/// </summary>
public static class ScytheConfig
{
    /// <summary>Seconds the whole swing lasts, pull-back included: the scythe's pace.</summary>
    public const float ReapSeconds = 1.4f;

    /// <summary>How many enemies the sweep strikes at most, nearest first, over the forward hemisphere.</summary>
    public const int ReapTargets = 4;

    /// <summary>The sweep's knockback, as a multiple of a punch's shove.</summary>
    public const float ReapShoveFactor = 1.4f;

    /// <summary>The weight of the hit-stop a connecting sweep asks for (see <c>SwingHitStop.SecondsFor</c>).</summary>
    public const float ReapHitStopWeight = 0.7f;

    /// <summary>Blocks ahead of the feet the harvest is centered on when the aim rests on no block.</summary>
    public const float ReapAheadBlocks = 2f;
}
