using System;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs.Deaths;

/// <summary>
/// How the fallen Antlered One's body goes, as a function of the seconds since the killing blow alone: it turns to gray
/// stone, moss closes over it from the floor up, and at last all of it comes apart from the top down. Its antlers never turn:
/// they keep their leaves and their light to the end. GL-free.
/// </summary>
internal static class StagDecay
{
    private const string AntlerPrefix = "Antler";

    public static bool IsAntler(string part) => part.StartsWith(AntlerPrefix, StringComparison.Ordinal);

    /// <summary>The decay of the part named <paramref name="part"/>, <paramref name="age"/> seconds in, on a floor at
    /// <paramref name="floor"/>.</summary>
    public static BodyDecay Of(string part, float age, float floor)
    {
        var gone = Gone(age, floor);
        if (IsAntler(part)) return gone;
        var stone = MathUtils.InverseLerp(GardenDeathConfig.StagStoneFrom, GardenDeathConfig.StagStoneTo, age);
        return gone with
        {
            Wither = new Vector4(GardenDeathConfig.StoneLinear, stone * GardenDeathConfig.StagStoneShare),
            Overgrowth = MathUtils.InverseLerp(GardenDeathConfig.StagMossFrom, GardenDeathConfig.StagMossTo, age),
            // The moss is over the back before the antlers above it start to go
            Top = floor + (age < GardenDeathConfig.StagDissolveFrom
                ? GardenDeathConfig.StagBodyTopBlocks
                : GardenDeathConfig.StagTopBlocks),
        };
    }

    /// <summary>The coming apart alone: what the plants on the body take.</summary>
    public static BodyDecay Gone(float age, float floor) => new(Vector4.Zero, 0f,
        MathUtils.InverseLerp(GardenDeathConfig.StagDissolveFrom, GardenDeathConfig.StagDissolveTo, age),
        floor - 0.1f, floor + GardenDeathConfig.StagTopBlocks,
        new Vector4(GardenDeathConfig.LeafRimLinear, GardenDeathConfig.LeafRimGlow));
}
