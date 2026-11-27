namespace VoxelEngine.Entities.Wildlife;

/// <summary>When a species of the wild is about: any time, only by day (butterflies, beetles) or only by night
/// (fireflies). A spawn keeps to its hours (<c>WildlifeSpawnRule.Hours</c>) and a critter out of them fades out.</summary>
public enum CritterHours : byte
{
    Any = 0,
    Day = 1,
    Night = 2,
}

/// <summary>The rule of <see cref="CritterHours"/>.</summary>
public static class CritterHoursRule
{
    /// <summary>Night factor (<c>DayCycle.NightFactor</c>) past which it is night for the critters.</summary>
    public const float NightFrom = 0.5f;

    /// <summary>Whether <paramref name="hours"/> admit the time whose night factor is <paramref name="night"/>.</summary>
    public static bool Admits(CritterHours hours, float night) => hours switch
    {
        CritterHours.Day => night < NightFrom,
        CritterHours.Night => night >= NightFrom,
        _ => true,
    };
}
