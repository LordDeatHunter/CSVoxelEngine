namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the igloos of the frost lands (<c>WorldGen/Igloos</c>): big domed halls of igloo bricks with a crawl
/// tunnel, a fire pit and lamps, some with side domes or a cellar, some lived in by a yeti that guards a hoard and some
/// abandoned. Lengths are blocks.
/// </summary>
public static class IglooConfig
{
    /// <summary>Whether igloos generate (<c>VOXEL_WORLDGEN_OFF=Igloos</c> switches them off).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("Igloos");

    // --- Where they stand: one hashed candidate cell of CellBlocks, which tries SiteAttempts centers and keeps the
    // first that fits. A cell on the frozen wasteland holds one with FrozenChance, one on snowed-over taiga with
    // TaigaChance; the rest of the world holds none ---
    public const int CellBlocks = 176;
    public const int SiteAttempts = 12;
    public const float FrozenChance = 0.9f;
    public const float TaigaChance = 0.08f;

    // --- The hall: a hemisphere of MinRadius..MaxRadius (15 to 21 blocks across) one brick thick over a brick floor,
    // with a smoke hole over the fire pit ---
    public const int MinRadius = 7;
    public const int MaxRadius = 10;

    /// <summary>How far the crawl tunnel runs out past the hall's wall, and how far its approach is cleared beyond
    /// its mouth.</summary>
    public const int TunnelMinLength = 3;
    public const int TunnelMaxLength = 5;
    public const int TunnelApproach = 2;

    /// <summary>A side dome's radius, and how far past the hall's radius its center stands (so its room cuts an
    /// arched doorway through the hall's wall).</summary>
    public const int SideDomeRadius = 4;
    public const int SideDomeOffset = 2;
    public const float SideDomeChance = 0.45f;

    /// <summary>The smallest hall a cellar fits under, how deep its floor lies under the hall's, and how often a hall
    /// big enough has one.</summary>
    public const int CellarMinRadius = 8;
    public const int CellarDepth = 4;
    public const float CellarChance = 0.4f;

    /// <summary>How deep the brick foundation reaches under the floor where the ground falls away.</summary>
    public const int FoundationDepth = 3;

    /// <summary>The farthest an igloo writes from its center column: the tunnel and its approach, or a side dome.</summary>
    public const int Reach = MaxRadius + TunnelMaxLength + TunnelApproach + 1;

    // --- The site: every column sampled each SampleStep over the hall's disc and LevelMargin round it lies within
    // MaxStep of the center's ground and is dry, so no frost crack, pond or slope runs under the hall ---
    public const int MaxStep = 3;
    public const int SampleStep = 2;
    public const int LevelMargin = 2;

    /// <summary>How often an igloo is lived in (a yeti guards its hoard); the rest stand abandoned, their domes holed
    /// and drifted with snow.</summary>
    public const float LivedInChance = 0.5f;

    /// <summary>The share of an abandoned dome's upper bricks that have fallen in, and of its floor that snow has
    /// drifted over.</summary>
    public const float RuinHoleChance = 0.07f;
    public const float RuinDriftChance = 0.28f;

    public const int SiteCacheCapacity = 96;
    public const int SiteCacheGenerations = 4;

    // --- The dweller (IglooDwellers): a lived-in igloo's yeti stands by its fire pit once a player comes within
    // DwellerWakeBlocks of the hall ---
    public const float DwellerWakeBlocks = 40f;

    /// <summary>Seconds between the dwellers' checks.</summary>
    public const float DwellerCheckSeconds = 1.5f;

    /// <summary>How far behind the fire pit (away from the tunnel) the yeti stands when it is placed.</summary>
    public const float DwellerPitOffset = 2.5f;

    /// <summary>How long a hall stays empty after its yeti dies before another moves in: three days of lighting time.</summary>
    public const double DwellerRespawnSeconds = SkyConfig.DayLengthSeconds * 3;

    /// <summary>How many igloo cells out <c>/locate igloo</c> searches.</summary>
    public const int LocateRings = 12;
}
