namespace VoxelEngine.Entities.Hazards;

/// <summary>
/// The searches for a way round harm all mobs of a world share in one tick (<see cref="HazardConfig.SearchesPerTick"/>):
/// a crowd stopped at a lava flow takes a few ticks to spread round it instead of one long one. A mob that got none asks
/// again on the next tick. The authoritative simulation refills it before its mobs move.
/// </summary>
public sealed class HazardBudget
{
    private int _left = HazardConfig.SearchesPerTick;

    /// <summary>A new tick begins.</summary>
    public void Refill() => _left = HazardConfig.SearchesPerTick;

    /// <summary>Takes one search, or answers false when this tick has none left.</summary>
    public bool TryTake()
    {
        if (_left <= 0) return false;
        _left--;
        return true;
    }
}
