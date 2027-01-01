using System;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One animal's sleep: whether the night is deep enough for it (<see cref="IsDrowsy"/>) and whether it has lain
/// down (<see cref="IsAsleep"/>). It grows drowsy once the night (<c>DayCycle.NightFactor</c>) reaches its own
/// bedtime, so a herd lies down one by one through the dusk, and stops being drowsy only
/// <see cref="WildlifeConfig.SleepWakeHysteresis"/> below it, so it never flickers at the edge. Drowsy, at ease
/// and undisturbed it falls asleep; it wakes with the morning, when it is no longer at ease, or startled (somebody
/// too close, a blow), and a startled animal stays up for <see cref="WildlifeConfig.SleepRestlessSeconds"/>.
/// A <see cref="Nap"/> makes it want to lie down by day the same way for a while (a camel's rest), on the same rules.
/// GL-free.
/// </summary>
public sealed class AnimalSleep(float bedtime)
{
    private float _restless;
    private float _nap;

    /// <summary>Whether the night is deep enough for this animal to want to sleep.</summary>
    public bool IsDrowsy { get; private set; }

    /// <summary>Whether it wants to rest by day right now (<see cref="Nap"/>).</summary>
    public bool IsNapping => _nap > 0f;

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
        _nap = MathF.Max(0f, _nap - deltaTime);
        IsDrowsy = night >= (IsDrowsy ? bedtime - WildlifeConfig.SleepWakeHysteresis : bedtime);
        var wantsRest = IsDrowsy || IsNapping;

        if (IsAsleep)
        {
            if (!wantsRest) return Mirror(false);
            return (!atEase || disturbed) && Rouse();
        }

        return wantsRest && atEase && !disturbed && _restless <= 0f && Mirror(true);
    }

    /// <summary>Startles it awake (a blow, somebody too close): it stays up for
    /// <see cref="WildlifeConfig.SleepRestlessSeconds"/>. True when it was asleep.</summary>
    public bool Rouse()
    {
        _restless = WildlifeConfig.SleepRestlessSeconds;
        _nap = 0f;
        return Mirror(false);
    }

    /// <summary>Makes it want to rest for <paramref name="seconds"/> whatever the hour: it lies down as soon as it is
    /// at ease and undisturbed and gets up when the time is out (or stays down if the night has come meanwhile).</summary>
    public void Nap(float seconds) => _nap = MathF.Max(_nap, seconds);

    /// <summary>Sets the state outright, as a client's mirror takes the server's. True when it changed.</summary>
    public bool Mirror(bool asleep)
    {
        if (asleep == IsAsleep) return false;
        IsAsleep = asleep;
        return true;
    }
}
