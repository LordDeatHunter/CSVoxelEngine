using System.Numerics;
using VoxelEngine.Core;

namespace VoxelEngine.Config;

/// <summary>
/// What becomes of the garden bosses' bodies after their death clips (<c>Entities/GardenMobs/Deaths/</c>, shown by
/// <c>GardenBossDeaths</c>). Every time is in seconds since the killing blow; the clips themselves end at
/// 5 s (the Old Bloom) and 4 s (the Antlered One). Colors are sRGB unless they are named linear.
/// </summary>
public static class GardenDeathConfig
{
    /// <summary>The show is put up in steps this long, and only for a body this near the eye.</summary>
    public const float StepSeconds = 0.05f;
    public const float ShowRangeBlocks = 70f;

    // --- The Old Bloom: it dries out from its tips inward, its hearts go out one by one, and it blows off as dust ---

    public const float BloomDeathSeconds = 10f;
    public const float BloomWitherFrom = 1.4f;
    public const float BloomWitherTo = 6.3f;
    /// <summary>Its roots, the mound and the leaves on the floor dry out last.</summary>
    public const float BloomBaseWitherFrom = 2.8f;
    public const float BloomBaseWitherTo = 7f;
    /// <summary>When each heart starts to go out, and how long that takes it.</summary>
    public static readonly float[] BloomHeartsOut = [3.3f, 4.5f, 5.7f];
    public const float BloomHeartOutSeconds = 0.8f;
    public const float BloomDissolveFrom = 5.9f;
    public const float BloomDissolveTo = 9.8f;
    /// <summary>How high over the floor the dissolve starts: the top of the slumped body.</summary>
    public const float BloomTopBlocks = 4.3f;
    /// <summary>Dry straw, the burnt-out hearts and the crumbling rim, linear.</summary>
    public static readonly Vector3 StrawLinear = new(0.300f, 0.240f, 0.145f);
    public static readonly Vector3 EmberLinear = new(0.075f, 0.050f, 0.042f);
    public static readonly Vector3 DustRimLinear = new(0.400f, 0.345f, 0.250f);
    public const float BloomDustPerSecond = 170f;
    public const float BloomFlakesPerSecond = 9f;
    /// <summary>How the dust leaves: this far out and up over its life, winding this share of a turn round the body.</summary>
    public const float DustOutBlocks = 2.6f;
    public const float DustUpBlocks = 2.2f;
    public const float DustTurns = 0.24f;

    // --- The Antlered One: its body turns to stone and a garden grows over it, and out of it a stag of light gets up ---

    public const float StagDeathSeconds = 10.8f;
    public const float StagStoneFrom = 2.7f;
    public const float StagStoneTo = 4.6f;
    public const float StagStoneShare = 0.92f;
    public const float StagMossFrom = 3.5f;
    public const float StagMossTo = 6.6f;
    public const float StagDissolveFrom = 8.4f;
    public const float StagDissolveTo = 10.7f;
    /// <summary>How high over the floor its fallen body, and its antlers, reach.</summary>
    public const float StagBodyTopBlocks = 2.6f;
    public const float StagTopBlocks = 5.9f;
    public static readonly Vector3 StoneLinear = new(0.190f, 0.185f, 0.165f);
    public static readonly Vector3 LeafRimLinear = new(0.330f, 0.420f, 0.120f);
    public const float LeafRimGlow = 0.35f;

    /// <summary>The grass, ferns and flowers that come up on it, on its antlers flowers alone; how big, and how long each
    /// takes to open.</summary>
    public const int BodySprigs = 30;
    public const int AntlerSprigs = 16;
    public const float SprigMinSize = 0.34f;
    public const float SprigMaxSize = 0.62f;
    public const float SprigOpenSeconds = 0.75f;
    public const float SprigApartBlocks = 0.3f;

    /// <summary>The light that gathers in its antlers before the spirit gets up.</summary>
    public const float GatherFrom = 4.7f;
    public const float GatherTo = 6.4f;
    public const float GatherMotesPerSecond = 26f;

    // --- The spirit ---

    public const float SpiritFrom = 6.1f;
    /// <summary>It gets up by its death clip run backward from where the body had just fallen, stands and looks, turns and
    /// is off.</summary>
    public const float SpiritFallenAt = 2.55f;
    public const float SpiritRiseSeconds = 1.6f;
    public const float SpiritLookSeconds = 1.3f;
    public const float SpiritTurnSeconds = 0.45f;
    public const float SpiritRunSeconds = 1.75f;
    public const int SpiritBounds = 2;
    public const float SpiritRunBlocks = 17f;
    public const float SpiritBoundHeight = 1.9f;
    public const float SpiritClimbBlocks = 2.4f;
    /// <summary>The stretch of the leap clip a bound plays, from the spring to the landing.</summary>
    public const float SpiritLeapFrom = 0.6f;
    public const float SpiritLeapTo = 1.85f;
    /// <summary>The most it turns its head to look at somebody, in radians.</summary>
    public const float SpiritLookRadians = 1.25f;
    /// <summary>The share of its texels missing while it stands: a body of flakes, not a solid one.</summary>
    public const float SpiritThin = 0.47f;
    public const float SpiritFlicker = 0.035f;
    public const float SpiritMotesPerSecond = 22f;
    public const float SpiritRunMotesPerSecond = 70f;
    public static readonly Vector3 SpiritLinear = new(0.560f, 0.300f, 0.080f);
    public static readonly Vector3 SpiritRimLinear = new(0.800f, 0.470f, 0.150f);
    public const float SpiritTint = 0.62f;
    public const float SpiritAura = 0.7f;
    public const float SpiritRimGlow = 0.4f;
    public const float SpiritLight = 0.8f;

    /// <summary>Petals: a dusty rose and a pale straw, as the blossoms in the moss.</summary>
    public static readonly Vector3[] PetalColors = [new(0.80f, 0.55f, 0.58f), new(0.88f, 0.79f, 0.56f)];
    public const float StagLeavesPerSecond = 85f;
}
