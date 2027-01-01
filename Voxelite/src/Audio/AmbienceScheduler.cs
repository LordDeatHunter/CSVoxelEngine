using System;

namespace VoxelEngine.Audio;

/// <summary>
/// When the next ambience clip starts and from which pool, free of any audio device so tests drive it.
/// A clip is due a random gap after the previous one ends (<see cref="AudioConfig"/>'s per-pool gap
/// ranges, negative to overlap their fades). A due clip starts only while the eye is out in the open
/// (<see cref="AudioConfig.AmbienceMinOutdoorShare"/>); otherwise it waits
/// <see cref="AudioConfig.AmbienceRetrySeconds"/> and asks again, and it waits the same way while music plays.
/// Day or night is rolled against the dayness, so dawn and dusk mix both.
/// </summary>
internal sealed class AmbienceScheduler(Random random)
{
    private float _wait = Range(random, AudioConfig.AmbienceFirstDelayMinSeconds, AudioConfig.AmbienceFirstDelayMaxSeconds);

    /// <summary>
    /// Advances the timer by <paramref name="deltaSeconds"/>; true when a clip should start now, from the
    /// night pool when <paramref name="night"/>; never while <paramref name="musicPlays"/>. The caller reports the clip it started with
    /// <see cref="Started"/>; until it does, the timer is re-armed for a retry.
    /// </summary>
    public bool Tick(float deltaSeconds, float dayness, float outdoor, bool musicPlays, out bool night)
    {
        night = false;
        _wait -= Math.Max(0f, deltaSeconds);
        if (_wait > 0f) return false;
        _wait = AudioConfig.AmbienceRetrySeconds;
        if (musicPlays || outdoor < AudioConfig.AmbienceMinOutdoorShare) return false;
        night = IsNightPick(dayness, random.NextSingle());
        return true;
    }

    /// <summary>Arms the timer for the clip after one of <paramref name="clipSeconds"/> that just started.</summary>
    public void Started(float clipSeconds, bool night)
    {
        _wait = clipSeconds + (night
            ? Range(random, AudioConfig.NightAmbienceGapMinSeconds, AudioConfig.NightAmbienceGapMaxSeconds)
            : Range(random, AudioConfig.DayAmbienceGapMinSeconds, AudioConfig.DayAmbienceGapMaxSeconds));
    }

    /// <summary>A night clip for a uniform <paramref name="roll"/> in [0, 1) at or above the dayness.</summary>
    internal static bool IsNightPick(float dayness, float roll) => roll >= MathUtils.Clamp01(dayness);

    /// <summary>
    /// A uniform pick over <paramref name="count"/> clips that never repeats <paramref name="previous"/>
    /// (a pool of one keeps its only clip), so the same birdsong never plays twice running.
    /// </summary>
    internal static int PickClip(int count, int previous, Random random)
    {
        if (count <= 1) return 0;
        if (previous < 0 || previous >= count) return random.Next(count);
        var pick = random.Next(count - 1);
        return pick >= previous ? pick + 1 : pick;
    }

    private static float Range(Random random, float min, float max) => min + random.NextSingle() * (max - min);
}
