namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the caves in a Dynamic world's large sky islands (<c>WorldGen/Sky/Caves</c>). They are no feature of an island:
/// they are carved last, into whatever land its form and feature left, wherever that is thick enough.
/// </summary>
public static class SkyCaveConfig
{
    // --- Which islands ---

    /// <summary>The least reach of an island with caves, and the reach from which their chance is the great one's.</summary>
    public const float MinReach = 38f;
    public const float GreatReach = 62f;

    /// <summary>The chance of caves at those two reaches; the land refuses some.</summary>
    public const float SmallChance = 0.4f;
    public const float GreatChance = 0.92f;

    // --- The rock they keep ---

    /// <summary>The fewest cells of rock left over a cave, enough for what is built or grows on top, and under it. Only an
    /// opening cuts through.</summary>
    public const int Roof = 5;
    public const int Base = 4;

    /// <summary>The fewest cells of air a cave is high, and the headroom a passage is planned with.</summary>
    public const int MinHeight = 3;
    public const int Headroom = 6;

    /// <summary>Rock thinner than this is no floor or roof, and goes with the cave beside it.</summary>
    public const int ThinRock = 3;

    // --- Systems ---

    /// <summary>The reach from which an island has two chambers for certain, and three.</summary>
    public const float TwoChamberReach = 50f;
    public const float ThreeChamberReach = 68f;

    /// <summary>The chance of one chamber more under those reaches, and of a second way between two of three.</summary>
    public const float ExtraChamberChance = 0.4f;
    public const float LoopChance = 0.45f;

    /// <summary>The places a chamber and an opening try.</summary>
    public const int ChamberTries = 80;
    public const int OpeningTries = 160;

    /// <summary>How often an island tries its caves anew before its land refuses them.</summary>
    public const int Attempts = 4;

    /// <summary>The chance of a chamber of another kind than its system: a crystal pocket.</summary>
    public const float PocketChance = 0.25f;

    /// <summary>The share of the systems of each kind (<c>SkyCaveKind</c>), in a meadow and in the frost highland.</summary>
    public static readonly float[] KindShares = [0.36f, 0.24f, 0.24f, 0.16f];
    public static readonly float[] FrostKindShares = [0.24f, 0.28f, 0.16f, 0.32f];

    // --- Openings ---

    /// <summary>The blocks of reach for every opening in the flank after the first, and the most of them.</summary>
    public const float FlankReach = 52f;
    public const int MaxFlanks = 3;

    /// <summary>The chance of a way that climbs out onto the land, of a hole in the belly and of one in the roof.</summary>
    public const float RampChance = 0.6f;
    public const float BellyChance = 0.85f;
    public const float SkylightChance = 0.45f;

    /// <summary>The most rock an opening in the flank goes through, and a way up to the land, in blocks along it.</summary>
    public const int FlankMaxLength = 22;
    public const int RampMaxLength = 28;

    /// <summary>Least and most climb of a way up to the land for every block along it: under one, so it is walked.</summary>
    public const float RampMinSlope = 0.45f;
    public const float RampMaxSlope = 0.62f;

    /// <summary>The blocks between two openings.</summary>
    public const float OpeningSpacing = 16f;

    /// <summary>The blocks an opening keeps from a waystone terrace and the way down to it, in plan.</summary>
    public const float TerraceClearance = 5f;

    /// <summary>How much wider an opening is at the flank than the passage behind it, and its height there.</summary>
    public const float MouthFlare = 1.6f;
    public const float MouthHeight = 7f;

    /// <summary>The columns between the middle of an opening's way and any water at its height: past the widest one's wall.</summary>
    public const int OpeningWaterGap = 8;

    /// <summary>The most rock a hole through the belly or the roof goes through, and least and most radius of one.</summary>
    public const int ShaftMaxLength = 26;
    public const float ShaftMinRadius = 1.7f;
    public const float ShaftMaxRadius = 3.6f;

    // --- What is in them ---

    /// <summary>The chance of a pool in a chamber, its least and most radius and its depth.</summary>
    public const float PoolChance = 0.5f;
    public const float PoolMinRadius = 2f;
    public const float PoolMaxRadius = 4.5f;
    public const int PoolDepth = 2;

    /// <summary>The share of the systems whose deepest chamber hides a chest.</summary>
    public const float CacheChance = 0.25f;

    /// <summary>How far daylight and turf reach in from an opening, in blocks.</summary>
    public const float DaylightBlocks = 11f;

    /// <summary>The share of the floor that is sapphire in a crystal pocket and in any cave of the frost highland, against one in
    /// <see cref="SkyGroundConfig.FrostCrystalRate"/> on its land; and of the columns along a pocket's wall that bear a cluster.</summary>
    public const float PocketCrystalShare = 0.03f;
    public const float FrostCrystalShare = 0.009f;
    public const float PocketClusterShare = 0.2f;

    /// <summary>One ceiling column in this many hangs a light, in a chamber and in a passage.</summary>
    public const int ChamberLampRate = 75;
    public const int PassageLampRate = 420;

    /// <summary>The share of the ceiling that hangs a vine in daylight and in the thickest patches of a chamber, and the longest one.</summary>
    public const float DaylightVineShare = 0.24f;
    public const float ChamberVineShare = 0.14f;
    public const int VineMaxLength = 8;

    /// <summary>How far <c>/locate</c> looks for a sky cave, in blocks.</summary>
    public const int LocateBlocks = 1600;
}
