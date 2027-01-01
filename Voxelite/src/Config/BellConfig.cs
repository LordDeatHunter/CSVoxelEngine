namespace VoxelEngine.Config;

/// <summary>Tuning of a rung bell (<c>BellSwings</c>).</summary>
public static class BellConfig
{
    /// <summary>How long a struck bell swings before it hangs still again, in seconds.</summary>
    public const float SwingSeconds = 4.5f;

    /// <summary>How many times it swings out and back in that time.</summary>
    public const float SwingCycles = 4.5f;

    /// <summary>How far the first swing would lean if it did not fade, in degrees.</summary>
    public const float SwingDegrees = 17f;

    /// <summary>A bell rung again this soon after the last stroke ignores the hand, in seconds.</summary>
    public const float RingCooldownSeconds = 0.8f;

    /// <summary>How long a bell struck mid-swing takes to lose the lean it still had, in seconds.</summary>
    public const float CarrySeconds = 0.35f;
}
