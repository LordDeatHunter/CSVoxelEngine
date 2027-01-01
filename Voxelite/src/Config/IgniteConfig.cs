namespace VoxelEngine.Config;

/// <summary>Tuning for the spark-striking items (<c>IgniteItem</c>: the firestarter, flint and steel).</summary>
public static class IgniteConfig
{
    /// <summary>
    /// A strike whose spark did not catch waits only this fraction of the item's <c>useDelay</c> before it can strike
    /// again, so a miss feels snappy; a strike that caught keeps the full delay. One fraction for every ignite item, so
    /// the slower firestarter and the quicker flint and steel keep their relative pace.
    /// </summary>
    public const float FailedStrikeDelayFraction = 0.25f;
}
