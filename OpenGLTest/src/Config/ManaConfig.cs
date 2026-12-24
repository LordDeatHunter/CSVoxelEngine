namespace VoxelEngine.Config;

/// <summary>
/// Mana tuning (<see cref="VoxelEngine.Player.PlayerMana"/>): a small pool that grows with the aspects
/// the player has learned, and a slow refill. A typical spell should cost 20-40% of the pool, so the player has
/// to choose what to cast (a spell's cost is its parts' summed costShare times <see cref="StartMax"/>, see
/// <see cref="VoxelEngine.Content.Spells.SpellRecipe"/>).
/// </summary>
public static class ManaConfig
{
    /// <summary>The pool of a player who has learned no aspect.</summary>
    public const int StartMax = 100;

    /// <summary>How much the pool grows for each aspect the player has learned, its greater tier counting again.</summary>
    public const int MaxPerLearnedAspect = 10;

    /// <summary>The largest pool; the wire reader clamps a reported max to it.</summary>
    public const int MaxCap = 300;

    /// <summary>
    /// Seconds an empty pool takes to refill. The rate scales with the max, so a grown pool refills in
    /// the same time.
    /// </summary>
    public const float RegenFullSeconds = 150f;
}
