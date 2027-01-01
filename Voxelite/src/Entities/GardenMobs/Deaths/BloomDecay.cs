using System;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs.Deaths;

/// <summary>
/// How the dead Old Bloom goes, as a function of the seconds since the killing blow alone: while it still slumps its color
/// drains out of it from the tips inward, its three hearts go out one after another, and then all of it crumbles from the
/// top down. GL-free.
/// </summary>
internal static class BloomDecay
{
    private const string BasePart = "Base";

    /// <summary>The decay of the part named <paramref name="part"/>, the <paramref name="heart"/>-th heart (-1: none),
    /// <paramref name="age"/> seconds in, on a floor at <paramref name="floor"/>.</summary>
    public static BodyDecay Of(string part, int heart, float age, float floor)
    {
        var wither = heart >= 0
            ? new Vector4(GardenDeathConfig.EmberLinear, HeartOut(heart, age))
            : new Vector4(GardenDeathConfig.StrawLinear, part == BasePart
                ? MathUtils.InverseLerp(GardenDeathConfig.BloomBaseWitherFrom, GardenDeathConfig.BloomBaseWitherTo, age)
                : MathUtils.InverseLerp(GardenDeathConfig.BloomWitherFrom, GardenDeathConfig.BloomWitherTo, age));
        return new BodyDecay(wither, 0f,
            MathUtils.InverseLerp(GardenDeathConfig.BloomDissolveFrom, GardenDeathConfig.BloomDissolveTo, age),
            floor - 0.1f, floor + GardenDeathConfig.BloomTopBlocks, new Vector4(GardenDeathConfig.DustRimLinear, 0f));
    }

    /// <summary>How far heart <paramref name="heart"/> has gone out, 0..1.</summary>
    public static float HeartOut(int heart, float age) =>
        MathUtils.Clamp01((age - GardenDeathConfig.BloomHeartsOut[heart]) / GardenDeathConfig.BloomHeartOutSeconds);
}
