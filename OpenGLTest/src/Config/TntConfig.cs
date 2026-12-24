namespace VoxelEngine.Config;

/// <summary>Tuning of TNT (<c>Simulation/TntManager</c>): what a blast leaves of what it breaks.</summary>
public static class TntConfig
{
    /// <summary>The chance each natural block a blast clears drops what mining it would: a blast opens rock fast, but
    /// scatters most of it to dust, so ore is still best dug by hand. A player's own build always drops, and so does a
    /// block popped for losing its support.</summary>
    public const float BlastDropChance = 0.3f;
}
