using System;
using System.Numerics;

namespace VoxelEngine.Entities.Ents;

/// <summary>How a dead <see cref="ForestEnt"/> goes, as a function of the seconds since the killing blow alone, so a client's
/// mirror shows the same: its crown turns and sheds, its eyes go out, and the forest takes the fallen trunk back
/// (<see cref="EntDeathConfig"/>). GL-free.</summary>
internal static class EntDecay
{
    private const string EyesPart = "Eyes";

    /// <summary>Whether the part named <paramref name="part"/> is leaves, which go long before the wood.</summary>
    public static bool IsLeaves(string part) =>
        part == "Crown" || part == "Beard" || part.StartsWith("Leaves", StringComparison.Ordinal);

    /// <summary>The decay of the part named <paramref name="part"/>, <paramref name="age"/> seconds in, on ground at
    /// <paramref name="floor"/>.</summary>
    public static BodyDecay Of(string part, float age, float floor)
    {
        if (IsLeaves(part))
            return BodyDecay.Scattered(MathUtils.InverseLerp(EntDeathConfig.LeafFallFrom, EntDeathConfig.LeafFallTo, age),
                    new Vector4(EntDeathConfig.AutumnLinear, 0f))
                with { Wither = new Vector4(EntDeathConfig.AutumnLinear,
                    MathUtils.InverseLerp(EntDeathConfig.AutumnFrom, EntDeathConfig.AutumnTo, age)) };

        var wither = part == EyesPart
            ? new Vector4(EntDeathConfig.EyeLinear, MathUtils.InverseLerp(EntDeathConfig.EyesOutFrom, EntDeathConfig.EyesOutTo, age))
            : new Vector4(EntDeathConfig.GrayLinear,
                EntDeathConfig.GrayShare * MathUtils.InverseLerp(EntDeathConfig.GrayFrom, EntDeathConfig.GrayTo, age));
        return new BodyDecay(wither, MathUtils.InverseLerp(EntDeathConfig.MossFrom, EntDeathConfig.MossTo, age),
            MathUtils.InverseLerp(EntDeathConfig.DissolveFrom, EntDeathConfig.DissolveTo, age),
            floor - 0.1f, floor + EntDeathConfig.LyingTopBlocks, new Vector4(GardenDeathConfig.LeafRimLinear, 0f));
    }
}
