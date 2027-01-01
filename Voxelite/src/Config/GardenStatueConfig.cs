namespace VoxelEngine.Config;

/// <summary>
/// The Lost Garden's statues (<c>Simulation/Garden/GardenStatues</c>, <c>Rendering/Actors/StatuePasses</c>): how they turn a
/// head, hold a gift and crumble once their garden is conquered.
/// </summary>
public static class GardenStatueConfig
{
    // --- Heads and gifts ---
    /// <summary>How fast a head grinds round, radians a second.</summary>
    public const float HeadTurnRate = 0.9f;
    /// <summary>Seconds a gift takes to settle into the hands, how far it comes from and how wide it stands in them, in
    /// blocks.</summary>
    public const float GiftSeconds = 0.35f;
    public const float GiftRise = 0.35f;
    public const float GiftSize = 0.42f;
    /// <summary>How loud a gift laid into stone hands, or taken out of them, sounds (0..1).</summary>
    public const float GiftVolume = 0.6f;

    // --- Crumbling ---
    /// <summary>Seconds a statue cracks and trembles before it breaks.</summary>
    public const float TremorSeconds = 1.1f;
    /// <summary>Seconds between one statue breaking and the next, from the one nearest a player outward, and the most that all
    /// of a garden's take together.</summary>
    public const float BreakStepSeconds = 0.25f;
    public const float BreakSpreadSeconds = 1.6f;
    /// <summary>A statue farther than this from every player breaks at once, with no show: whoever comes finds rubble.</summary>
    public const float ShowBlocks = 48f;
    /// <summary>How far a trembling statue is shaken, in blocks, and how often a second.</summary>
    public const float TremorReach = 0.022f;
    public const float TremorRate = 17f;
    /// <summary>The share of the tremor after which the stone shows its cracks.</summary>
    public const float CrackShare = 0.3f;
    /// <summary>Seconds the pieces of a broken one fall and lie before they are gone.</summary>
    public const float PieceSeconds = 1.8f;
    /// <summary>The chips and dust of a break: how many, how fast and how big.</summary>
    public const int BreakChips = 34;
    public const float BreakChipSpeed = 3.2f;
    public const float BreakChipSize = 0.09f;
    /// <summary>How hard a break shakes a camera (trauma), within how far fully and out to how far at all.</summary>
    public const float BreakShake = 0.3f;
    public const float BreakShakeNearBlocks = 3f;
    public const float BreakShakeRangeBlocks = 22f;
    /// <summary>How loud the stone grinds before the breaks, and how loud each break is (0..1).</summary>
    public const float GrindVolume = 0.7f;
    public const float BreakVolume = 1f;

    // --- Drawing ---
    /// <summary>How far from the camera a figure is drawn, in blocks.</summary>
    public const float DrawDistance = 112f;
}
