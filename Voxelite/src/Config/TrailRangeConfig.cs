namespace VoxelEngine.Config;

/// <summary>
/// The trailed ranges' knobs (<c>WorldGen/Ranges/TrailRanges</c>, Dynamic worlds only): the great ranges, about twice as
/// high as a craggy range and standing through the block clouds, and the mid ranges between the two in size, both climbed by
/// walkable trails that are cut into the wall under hanging rock in some stretches and run out on a rock shoulder in others.
/// Their bodies follow <see cref="CraggyRangeConfig"/>'s cross section, ribs, ledges and hollows. Changing a cell size, a
/// salt or a shape number re-lays every trailed range of an existing seed.
/// </summary>
public static class TrailRangeConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("TrailRange");

    // --- Seed offsets and salts (audited unused) ---
    public const int RoughSeedOffset = 635;
    /// <summary>The candidate hash salts, "MRNG" and near "GRNG".</summary>
    public const int GreatSalt = 0x47525FCA;
    public const int MidSalt = 0x4D524E47;

    /// <summary>
    /// The highest a great range's rock may stand: over the block clouds it pierces
    /// (<see cref="WorldGenerationConfig.CloudSlabTopY"/>), and with a head's room under the sky islands' cloud sea
    /// (<see cref="SkyIslandConfig.CloudSeaBottomY"/>), so a summit belongs to the overworld for the map, the climate and
    /// the spawns alike.
    /// </summary>
    public const int CeilingHeight = 286;

    // --- Where ---

    public const int GreatCellBlocks = 950;
    public const float GreatChance = 0.9f;
    public const int MidCellBlocks = 900;
    public const float MidChance = 0.8f;
    /// <summary>Spots and headings a cell tries.</summary>
    public const int SpotTries = 240;
    /// <summary>After this many a great range no longer asks for ground free of craggy ranges, and takes a place.</summary>
    public const int FreeSpotTries = 180;
    /// <summary>Trails tried before a spot is given up for having no way to the top.</summary>
    public const int TrailTries = 32;

    /// <summary>How far from a craggy range's foot a trailed one keeps its crest line, as a share of its own width: under 1
    /// the feet of the two may run into each other, and the higher ground stands.</summary>
    public const float CraggyGapShare = 0.55f;

    // --- The great ranges' bodies ---

    public const float GreatMinHalfLength = 170f;
    public const float GreatMaxHalfLength = 330f;
    public const float GreatMinWidth = 168f;
    public const float GreatMaxWidth = 214f;
    public const float GreatMaxBend = 80f;
    /// <summary>The main summit's rise over the base land; the ceiling takes the top off the highest.</summary>
    public const float GreatMinHeight = 204f;
    public const float GreatMaxHeight = 236f;
    /// <summary>A range the ceiling squashes below this rise is refused.</summary>
    public const float GreatMinClampedHeight = 190f;

    // --- The mid ranges' bodies: under the clouds like the craggy ranges ---

    public const float MidMinHalfLength = 90f;
    public const float MidMaxHalfLength = 210f;
    public const float MidMinWidth = 105f;
    public const float MidMaxWidth = 150f;
    public const float MidMaxBend = 60f;
    public const float MidMinHeight = 84f;
    public const float MidMaxHeight = 128f;
    public const float MidMinClampedHeight = 72f;

    /// <summary>Blocks kept under a tier's ceiling by the smooth crest, for the teeth on it.</summary>
    public const float CeilingMargin = 7f;
    /// <summary>How far (blocks) the crest line's teeth stand up from the smooth skyline and cut into it.</summary>
    public const float GreatTeeth = 11f;
    public const float MidTeeth = 6f;
    /// <summary>Ribs against a craggy range's (<see cref="CraggyRangeConfig.RibBlocks"/>).</summary>
    public const float GreatRibBlocks = 6f;

    // --- Trails: the way they climb ---

    /// <summary>Climb per block along a trail, drawn anew for each leg, and the most any stretch may have: well under one
    /// block a block, so a trail rises in single steps.</summary>
    public const float MinGrade = 0.2f;
    public const float MaxGrade = 0.33f;
    public const float SteepestGrade = 0.4f;
    /// <summary>Rise over the base land a trail starts at: where the foot is the range's own ground.</summary>
    public const float StartRise = 13f;
    /// <summary>Share of the main summit's rise a trail must reach.</summary>
    public const float GoalShare = 0.86f;
    /// <summary>Share of the main summit's rise a trail must climb itself, however high the foot it starts from.</summary>
    public const float LeastClimbShare = 0.55f;
    /// <summary>Length (blocks) of a leg between two switchbacks, at least and at most.</summary>
    public const float MinLeg = 64f;
    public const float MaxLeg = 420f;
    /// <summary>Radius (blocks) of a switchback, and how long the two legs take to come back to the flank, per block of
    /// slope: until then the lower one stands out and the upper one is cut in.</summary>
    public const float TurnRadius = 5f;
    public const float TurnEasePerSlope = 15f;
    /// <summary>Steepest flank a switchback is laid on.</summary>
    public const float TurnMaxSlope = 2.3f;
    /// <summary>Least distance between two legs, and the distance under which neither carries a roof.</summary>
    public const float LegGap = 8.2f;
    public const float RoofLegGap = 14f;

    // --- Trails: their shape ---

    /// <summary>Half the width of a trail (blocks): three to five blocks across.</summary>
    public const float MinHalfWidth = 1.6f;
    public const float MaxHalfWidth = 2.4f;
    /// <summary>How far (blocks) a carved stretch lies inside the smooth face and an extruding one outside it.</summary>
    public const float CarveInset = 3.6f;
    public const float ExtrudeOutset = 5f;
    /// <summary>Length (blocks) of a stretch of one kind, and of the plain ledge between two.</summary>
    public const float MinStretch = 24f;
    public const float MaxStretch = 52f;
    public const float MinPlain = 10f;
    public const float MaxPlain = 26f;
    /// <summary>Chance a stretch between two plain ones is carved, where the face can carry it, and not extruding.</summary>
    public const float CarveShare = 0.62f;
    /// <summary>Length (blocks) over which one kind eases into the next.</summary>
    public const float StretchEase = 9f;
    /// <summary>Mean slope of the face a carved stretch needs over it, and an extruding one under it.</summary>
    public const float CarveMinSlope = 1.1f;
    public const float ExtrudeMinSlope = 0.6f;
    /// <summary>Clear cells over a roofed trail, how many more under the middle of the arch, and the least rock over
    /// them.</summary>
    public const int Headroom = 4;
    public const float ArchLift = 2.7f;
    public const int MinRoof = 3;
    /// <summary>How far (blocks) from its middle line a trail reshapes the flank.</summary>
    public const float ShapeReach = 20f;
    /// <summary>Distance from a trail inside which no hollow opens in the flank.</summary>
    public const float HollowGap = 26f;
    /// <summary>Share of the drop side that carries a stretch of broken rim, in runs of this many blocks.</summary>
    public const float RimShare = 0.3f;
    public const float RimRunBlocks = 7f;

    // --- Surface ---

    /// <summary>How much higher than on other land the bare rock line stands before a trailed range's snow begins, over a
    /// temperate and over a warm or dry climate, so a high flank shows rock before its snow cap.</summary>
    public const float SnowLift = 78f;
    public const float WarmSnowLift = 128f;
    /// <summary>Slope of the smooth face past which snow slides off it, in patches.</summary>
    public const float SnowShedSlope = 1.7f;
    /// <summary>Height over which a trail wears no moss, grass or soil.</summary>
    public const int BareTrailHeight = 150;
    /// <summary>Rise over its foot from which a trailed range's gentle ground is bare as well, in a land so high that
    /// <see cref="CraggyRangeConfig.GreenTopHeight"/> alone would bare it from the foot.</summary>
    public const float GreenRise = 36f;

    // --- Clouds ---

    /// <summary>How far under the block clouds the smooth flank stands where they begin to thin toward a range, and where
    /// they have ended, so no cloud lies against the rock or on a trail.</summary>
    public const float CloudThinDepth = 78f;
    public const float CloudEndDepth = 46f;

    // --- Cache ---
    public const int CacheCapacity = 512;
    public const int CacheGenerations = 4;
}
