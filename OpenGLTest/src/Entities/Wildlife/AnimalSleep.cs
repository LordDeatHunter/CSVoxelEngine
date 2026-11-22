using System;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One animal's sleep: whether the night is deep enough for it (<see cref="IsDrowsy"/>) and whether it has lain
/// down (<see cref="IsAsleep"/>). It grows drowsy once the night (<c>DayCycle.NightFactor</c>) reaches its own
/// bedtime, so a herd lies down one by one through the dusk, and stops being drowsy only
/// <see cref="WildlifeConfig.SleepWakeHysteresis"/> below it, so it never flickers at the edge. Drowsy, at ease
/// and undisturbed it falls asleep; it wakes with the morning, when it is no longer at ease, or startled (somebody
/// too close, a blow), and a startled animal stays up for <see cref="WildlifeConfig.SleepRestlessSeconds"/>.
/// GL-free.
/// </summary>
public sealed class AnimalSleep(float bedtime)
{
    private float _restless;

    /// <summary>Whether the night is deep enough for this animal to want to sleep.</summary>
    public bool IsDrowsy { get; private set; }

    /// <summary>Whether it sleeps right now.</summary>
    public bool IsAsleep { get; private set; }

    /// <summary>
    /// One frame at <paramref name="night"/> (0 full day .. 1 full night). <paramref name="atEase"/> is whether
    /// the animal could sleep as it is (on the ground, calm), <paramref name="disturbed"/> whether somebody is
    /// too close. True when it fell asleep or woke this frame.
    /// </summary>
    public bool Tick(float night, bool atEase, bool disturbed, float deltaTime)
    {
        _restless = MathF.Max(0f, _restless - deltaTime);
        IsDrowsy = night >= (IsDrowsy ? bedtime - WildlifeConfig.SleepWakeHysteresis : bedtime);

        if (IsAsleep)
        {
            if (!IsDrowsy) return Mirror(false);
            return (!atEase || disturbed) && Rouse();
        }

        return IsDrowsy && atEase && !disturbed && _restless <= 0f && Mirror(true);
    }

    /// <summary>Startles it awake (a blow, somebody too close): it stays up for
    /// <see cref="WildlifeConfig.SleepRestlessSeconds"/>. True when it was asleep.</summary>
    public bool Rouse()
    {
        _restless = WildlifeConfig.SleepRestlessSeconds;
        return Mirror(false);
    }

    /// <summary>Sets the state outright, as a client's mirror takes the server's. True when it changed.</summary>
    public bool Mirror(bool asleep)
    {
        if (asleep == IsAsleep) return false;
        IsAsleep = asleep;
        return true;
    }
}
