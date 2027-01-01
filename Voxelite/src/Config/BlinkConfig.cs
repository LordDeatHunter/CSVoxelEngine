namespace VoxelEngine.Config;

/// <summary>The rhythm a character blinks in (<c>Player/Look/EyeBlink</c>).</summary>
public static class BlinkConfig
{
    /// <summary>The shortest and the longest time from one blink to the next, seconds.</summary>
    public const float MinGapSeconds = 2f, MaxGapSeconds = 6f;

    /// <summary>Seconds the lids are half down, on the way to shut and again on the way back.</summary>
    public const float HalfSeconds = 0.045f;

    /// <summary>Seconds the eyes are shut.</summary>
    public const float ShutSeconds = 0.08f;

    /// <summary>The share of the blinks that are double ones.</summary>
    public const float DoubleShare = 0.15f;

    /// <summary>Seconds the eyes are open between the two of a double blink.</summary>
    public const float DoubleRestSeconds = 0.12f;
}
