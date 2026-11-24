namespace VoxelEngine.Config;

/// <summary>
/// Stamina tuning (<see cref="VoxelEngine.Player.PlayerStamina"/>): a generous pool that refills faster the less
/// the player does. Sprinting drains it, and jumps, guard raises, blocks and heavy attacks spend from it.
/// </summary>
public static class StaminaConfig
{
    /// <summary>The size of the pool.</summary>
    public const float Max = 100f;

    /// <summary>Refill per second standing still on the ground (or floating idle in water).</summary>
    public const float IdleRegenPerSecond = 35f;

    /// <summary>Refill per second walking, sneaking or swimming.</summary>
    public const float WalkRegenPerSecond = 20f;

    /// <summary>Refill per second in the air (a jump, a fall).</summary>
    public const float AirborneRegenPerSecond = 8f;

    /// <summary>Drain per second while sprinting: a full pool lasts about eleven seconds of sprint.</summary>
    public const float SprintDrainPerSecond = 9f;

    /// <summary>Seconds after a spend (or the end of a sprint) before the pool starts refilling.</summary>
    public const float RegenPauseSeconds = 0.5f;

    /// <summary>What a jump costs (a ground jump, a swim hop or an air jump). Refused when the pool is short.</summary>
    public const float JumpCost = 5f;

    /// <summary>The share of the pool an emptied (exhausted) player must refill before sprinting again.</summary>
    public const float ExhaustedRecoverShare = 0.25f;
}
