namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the desert pyramids (<c>WorldGen/Pyramids</c>, <c>Simulation/Pyramids</c>): where they stand, their stepped
/// shape and the dune half burying them, the dungeon inside (grid, levels, rooms), and the traps' timing and harm. The
/// mummies' and the pharaoh's numbers are in <see cref="PyramidMobConfig"/>. Dynamic worlds only.
/// </summary>
public static class PyramidConfig
{
    // --- Placement (PyramidPlacement) ---
    /// <summary>One hashed candidate per cell this many blocks square; rare by the cell and by the desert rule.</summary>
    public const int CellBlocks = 1152;
    /// <summary>The share of cells that roll a candidate at all (most fail the desert rule after).</summary>
    public const float Chance = 0.85f;
    /// <summary>No pyramid's reach comes nearer the origin than this.</summary>
    public const int SpawnClearRadius = 500;
    /// <summary>The base's half-width range (the base is 2 h + 1 blocks: 81 to 111).</summary>
    public const int MinHalfWidth = 40;
    public const int MaxHalfWidth = 55;
    /// <summary>Rows per step of the stepped faces, and how far each step recedes.</summary>
    public const int TierHeight = 4;
    public const int TierInset = 3;
    /// <summary>The smallest half-width the top step keeps (the flat summit).</summary>
    public const int SummitHalfWidth = 4;
    /// <summary>The sample spacing of the site's ground and biome check.</summary>
    public const int SiteSampleStep = 8;
    /// <summary>The least share of the ground samples round the footprint (the dunes' and the approach's apron) that lie in
    /// the desert; every footprint sample must.</summary>
    public const float MinApronDesertShare = 0.75f;
    /// <summary>How far past the footprint the ground check samples the apron (dry land, mostly desert).</summary>
    public const int ApronCheckBlocks = 32;
    /// <summary>The most the land under the footprint may climb from its lowest to its highest sample.</summary>
    public const int MaxGroundSpread = 18;
    /// <summary>Generated land never sits deeper than this under the sea level at a site (no sunken basins).</summary>
    public const int MinGroundY = 2;
    /// <summary>How far the dune bank on the buried side runs out from the face, and how high up the face it climbs
    /// (a share of the pyramid's height).</summary>
    public const int DuneLength = 56;
    public const float DuneRiseShare = 0.45f;
    /// <summary>How far past the porch the approach trench runs out before it meets the dunes.</summary>
    public const int ApproachLength = 18;
    /// <summary>Rows of air cleared over each exposed step, so no cactus or shrub stands on the pyramid.</summary>
    public const int ClearRowsAbove = 6;
    /// <summary>The site cache's capacity and generations (GenerationalCache).</summary>
    public const int SiteCacheCapacity = 64;
    public const int SiteCacheGenerations = 4;
    /// <summary>How many Chebyshev rings of cells round the searcher's own a <c>/locate pyramid</c> or a pyramid map scans
    /// (12 * 1152 blocks: most cells fail the desert rule, so the nearest pyramid is often 6 or 7 rings out, and a second map
    /// needs the next one), and how far out from
    /// the porch, down the approach, its teleport lands.</summary>
    public const int LocateRings = 12;
    public const int LocateLandingGapBlocks = 3;

    // --- The dungeon inside (PyramidLayoutBuilder) ---
    /// <summary>The room grid's pitch: rooms sit on a 3 x 3 grid of cells this far apart on each level.</summary>
    public const int GridPitch = 14;
    /// <summary>Air rows of an ordinary room; levels stand this many rows apart.</summary>
    public const int RoomHeight = 5;
    public const int LevelSpacing = 8;
    /// <summary>How many levels of rooms stand over the ground (level 0 at the ground).</summary>
    public const int UpperLevels = 3;
    /// <summary>How far under the ground the crypt's floor lies.</summary>
    public const int CryptDepth = 12;
    /// <summary>The rooms a layout keeps over the ground (the crypt's three are extra): the tree is pruned of side
    /// leaves until no more stand, which keeps a run near 10-15 minutes.</summary>
    public const int MaxUpperRooms = 17;
    /// <summary>Extra links laid over the spanning tree to make loops.</summary>
    public const int ExtraLoops = 2;

    // --- Traps (PyramidTraps) ---
    /// <summary>A dart's speed and the hit it deals (raw: the full bronze a pyramid is made for takes 22 off it).</summary>
    public const float DartSpeed = 18f;
    public const int DartDamage = 34;
    /// <summary>Seconds between a pressure tile's press and the darts leaving the wall (the click and puff), and how long
    /// before the same row fires again.</summary>
    public const float DartTellSeconds = 0.35f;
    public const float DartRearmSeconds = 2.2f;
    /// <summary>A spike tile's tell (rattle and dust) before the spikes stand, how long they stand, and the rest after.</summary>
    public const float SpikeTellSeconds = 0.7f;
    public const float SpikeUpSeconds = 1.4f;
    public const float SpikeRestSeconds = 1.2f;
    public const int SpikeDamage = 16;
    /// <summary>Seconds between two hits of standing spikes (or a pit's) on the same body.</summary>
    public const float SpikeHitSeconds = 0.6f;
    /// <summary>A crumbling tile gives way this long after a body first stands on it (its dust is the tell).</summary>
    public const float CrumbleSeconds = 0.8f;
    /// <summary>The sand room: seconds between the first step on its floor and the hatches opening (the trickle), and
    /// between two hatch rows giving way.</summary>
    public const float SandTellSeconds = 1.6f;
    public const float SandRowSeconds = 0.9f;
    /// <summary>The boulder: cells per second, the hit (raw) and its shove.</summary>
    public const float BoulderCellsPerSecond = 6f;
    public const float BoulderTellSeconds = 1.0f;
    // The rolling clip lasts a little longer than the boulder takes over this many cells
    public const int BoulderRollSoundCells = 5;
    public const int BoulderDamage = 56;
    public const float BoulderKnockbackSpeed = 9f;
    /// <summary>How near (blocks) a body must come to a sarcophagus for its mummy to rise.</summary>
    public const float SarcophagusWakeBlocks = 6f;
    /// <summary>Seconds between the site manager's scans for a pyramid round each player.</summary>
    public const float ScanSeconds = 1.5f;
    /// <summary>Trap writes (and treasury seal clears) per frame, under the tower writer's own cap.</summary>
    public const int MaxWritesPerFrame = 48;
}
