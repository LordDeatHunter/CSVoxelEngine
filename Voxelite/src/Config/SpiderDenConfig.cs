namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the spider dens (<see cref="VoxelEngine.WorldGen.Dens.SpiderDenSites"/>): where they sit, how big the
/// webbed cavern is, the cracks that tie it to the caves around and how thickly it is dressed.
/// </summary>
public static class SpiderDenConfig
{
    /// <summary>Whether worldgen digs dens at all.</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("SpiderDen");

    /// <summary>Dens are decided per 2^shift-block cell (256): each cell rolls <see cref="Chance"/> for one.</summary>
    public const int CellShift = 8;

    /// <summary>The share of cells that try a den; some tries fail on a shallow column or a volcano.</summary>
    public const float Chance = 0.75f;

    /// <summary>The further share of cells that try one in a Dynamic world (<see
    /// cref="VoxelEngine.WorldGen.Dens.ExtraDens"/>): dens added later, which give way to an outpost and to the chunks a
    /// world had already saved.</summary>
    public const float ExtraChance = 0.24f;

    /// <summary>How far a den's center keeps from its cell's edges, blocks, so a den and its cracks rarely meet the next.</summary>
    public const int CellMargin = 40;

    /// <summary>The cavern's horizontal radius range, blocks.</summary>
    public const float MinRadius = 10f;
    public const float MaxRadius = 15f;

    /// <summary>The cavern's height above its center as a share of its radius; the floor below is cut flat at
    /// <see cref="FloorShare"/> of that height under the center.</summary>
    public const float HeightShare = 0.55f;
    public const float FloorShare = 0.6f;

    /// <summary>The second horizontal axis as a share of the first, a range, so a den is an oval.</summary>
    public const float MinAspect = 0.75f;
    public const float MaxAspect = 1.2f;

    /// <summary>Rock kept over a den's roof under the ground at its center, and over the barrier under its floor.</summary>
    public const int Cover = 22;
    public const int BarrierMargin = 12;

    /// <summary>How much the shell's distance is pushed in and out by its lumpy warp, a share of the radius, and the
    /// warp's lattice spacing in blocks.</summary>
    public const float WarpAmplitude = 0.22f;
    public const float WarpSpacing = 7f;

    /// <summary>The cracks: how many leave a den, how long they run (one node a block) and how wide they start.</summary>
    public const int MinCracks = 3;
    public const int MaxCracks = 5;
    public const int MinCrackLength = 36;
    public const int MaxCrackLength = 64;
    public const float MinCrackRadius = 1.3f;
    public const float MaxCrackRadius = 1.9f;

    /// <summary>How far a crack's heading wanders each block (radians) and the steepest it climbs or dips.</summary>
    public const float CrackYawWander = 0.22f;
    public const float CrackMaxPitch = 0.35f;

    /// <summary>The farthest a den's cells (its cracks included) reach from its center, blocks: what a chunk searches.</summary>
    public const int Reach = (int)MaxRadius + MaxCrackLength + 4;

    /// <summary>Web density: the chance a cavern cell holds a cobweb deep inside, by the walls and roof, and along the
    /// first <see cref="CrackWebNodes"/> blocks of a crack.</summary>
    public const float InteriorWebChance = 0.03f;
    public const float WallWebChance = 0.5f;
    public const float CrackWebChance = 0.14f;
    public const int CrackWebNodes = 14;

    /// <summary>The share of the shell distance (0 at the center, 1 at the wall) past which webs thicken toward the
    /// wall chance.</summary>
    public const float WallWebFrom = 0.6f;

    /// <summary>The chance a floor cell holds a bone pile.</summary>
    public const float BoneChance = 0.05f;

    /// <summary>Blocks around the heart's chest kept clear of webs and bones, so it can be reached.</summary>
    public const int HeartClearRadius = 2;

    /// <summary>The chance a floor cell near the heart (within <see cref="EggSacRadiusShare"/> of the radius) holds an egg
    /// sac, outside the chest's clearing.</summary>
    public const float EggSacChance = 0.08f;
    public const float EggSacRadiusShare = 0.7f;

    // --- The living den (SpiderDenManager) ---

    /// <summary>How often each player's surroundings are checked for egg sacs to burst and a broodmother to raise, seconds.</summary>
    public const float CheckSeconds = 1.5f;

    /// <summary>How near a player an egg sac may burst on its own, blocks (from the feet), and the chance each sac in
    /// reach takes at each check: a den wakes around an intruder, but never all at once.</summary>
    public const float SacBurstRadius = 3.5f;
    public const float SacBurstChance = 0.1f;

    /// <summary>The least drop, blocks, that bursts the egg sacs under a landing body.</summary>
    public const float SacTrampleDrop = 1.2f;

    /// <summary>How far round the sac's cell its hatchlings appear, blocks.</summary>
    public const float HatchSpread = 0.6f;

    /// <summary>How long a den stays empty after its broodmother dies before she can return: two days of lighting time.</summary>
    public const double BroodmotherRespawnSeconds = SkyConfig.DayLengthSeconds * 2;

    /// <summary>Where the broodmother rises, blocks from the heart along +Z, on the den floor.</summary>
    public const float BroodmotherHeartOffset = 3f;

    /// <summary>The chance a cave spawn inside a den is a spider, whatever the cave biome (the rest roll as usual).</summary>
    public const float DenSpiderSpawnChance = 0.85f;

    /// <summary>How long a mob caught in a temporary web stays slowed after it last touched one, as a share of the
    /// <c>slowness</c> effect's own duration (renewed every frame it stays caught).</summary>
    public const float TempWebSlownessScale = 0.4f;

    /// <summary>How many den cells around a searcher <c>/locate den</c> looks through.</summary>
    public const int LocateRings = 6;
}
