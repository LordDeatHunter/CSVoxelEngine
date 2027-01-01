namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the desert hollows (<c>WorldGen/DesertHollows/</c>, Dynamic worlds only): wide basins of bare bedded rock broken
/// into the red-sand desert, with fins and capped towers standing in them and deep winding clefts in the middle.
/// Every size is in blocks and every depth is counted down from the hollow's datum, the level of the plain round it.
/// Changing a cell size, a salt or a shape number re-lays every hollow of an existing seed.
/// </summary>
public static class DesertHollowConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("DesertHollow");

    /// <summary>The candidate hash salt ("HOLO"), and those of the value noises the shape reads.</summary>
    public const int Salt = 0x484F4C4F;
    public const int ScallopSalt = 0x484F5343;
    public const int FeetSalt = 0x484F4645;
    public const int FluteSalt = 0x484F464C;
    public const int LeanSalt = 0x484F4C45;
    public const int JointSalt = 0x484F4A54;
    public const int BedSalt = 0x484F4244;
    public const int SandSalt = 0x484F5344;
    public const int CapSalt = 0x484F4350;
    public const int SpillSalt = 0x484F5350;
    public const int RangeSalt = 0x484F5247;

    // --- Where: at most one per cell, at one of the cell's spots, a jittered grid of this step ---
    public const int CellBlocks = 1024;
    public const float Chance = 0.9f;
    public const int SpotStep = 36;
    /// <summary>No hollow within this many blocks of the origin spawn.</summary>
    public const int SpawnClearRadius = 320;
    /// <summary>The land under a hollow is read on a grid of this step.</summary>
    public const int GroundStep = 16;
    public const float MinDesertWeight = 0.5f;
    /// <summary>The share of the ground samples off the rim that must be red sand; inside the rim all but
    /// <see cref="MaxPaleInside"/> of them.</summary>
    public const float MinRedAround = 0.35f;
    public const float MaxPaleInside = 0.25f;
    /// <summary>The most the land may rise and fall over the basin and its apron, and over a raised rim, and the least it stands
    /// over the sea.</summary>
    public const float MaxLandSpread = 28f;
    public const float MaxRangeLandSpread = 60f;
    // The land at a range's foot may stand this far over the datum, so the range never meets the top of its band
    public const float MaxLandOverDatum = 40f;
    public const float MinLandAboveSea = 4f;
    public const int LandmarkGap = 4;
    /// <summary>The least ground between a hollow and the end of a dry tower's slope, which a few boulders lie past, and the step
    /// of the grid it is measured on.</summary>
    public const int TowerGap = 32;
    public const int TowerStep = 8;

    // --- The band: 128 rows from this far under the datum, less far where a range stands over it ---
    public const int DatumRow = 100;
    public const int RangeDatumRow = 76;
    /// <summary>The rock left under a cleft's floor in the band.</summary>
    public const int RowsUnderClefts = 6;

    // --- The basin ---
    public const float MinRadius = 56f;
    public const float MaxRadius = 92f;
    public const float Lobing = 0.26f;
    /// <summary>How much longer than its nominal radius the basin is; it is as much narrower across.</summary>
    public const float MinStretch = 1.08f;
    public const float MaxStretch = 1.32f;
    /// <summary>The scallops of the rim: how far the alcoves bite out between the headlands, large and small.</summary>
    public const float ScallopBlocks = 18f;
    public const float ScallopSpacing = 25f;
    public const float NotchBlocks = 7f;
    public const float NotchSpacing = 9f;
    /// <summary>The land is level with the datum this far outside the outline, and its own again this far out.</summary>
    public const float LevelBlocks = 6f;
    public const float ApronBlocks = 22f;
    public const float MinDepth = 23f;
    public const float MaxDepth = 30f;
    /// <summary>How much higher the basin's floor lies at its walls than in its middle.</summary>
    public const float FloorDish = 3f;

    // --- The walls: a pale cap bed over softer beds, broken into upright blocks ---
    public const float JointSpacing = 4.6f;
    public const float JointWidth = 0.75f;
    public const float JointCut = 1.2f;
    public const float BlockRelief = 2.6f;
    public const int CapRows = 3;
    public const int NeckRows = 4;
    public const float MinCapOverhang = 0.9f;
    public const float MaxCapOverhang = 2.3f;
    public const float LostCapShare = 0.13f;
    public const float NeckCut = 0.5f;
    public const float BedRelief = 1.5f;
    public const float Batter = 0.07f;

    // --- The level rim: higher on one side, capped in patches, worn where the cap is gone, buried by sand in places ---
    public const float MinTilt = 2f;
    public const float MaxTilt = 5f;
    /// <summary>A cap is left where the noise, raised by <see cref="NoseCaps"/> on the noses, passes this.</summary>
    public const float CapFrom = 0.74f;
    public const float CapSpacing = 27f;
    public const float NoseCaps = 0.3f;
    /// <summary>A fin or tower that has lost its cap.</summary>
    public const float BarePillarShare = 0.3f;
    public const float WornRows = 5f;
    public const float WornBlocks = 2f;
    public const float SpillFrom = 0.66f;
    public const float SpillSpacing = 38f;
    /// <summary>The share of the basin's depth the rim lies lower where sand spills over it, and the sand's slope.</summary>
    public const float SpillDrop = 0.5f;
    public const float SpillSlope = 0.6f;
    /// <summary>Hollows with a level rim that open out into the desert on one side.</summary>
    public const float OpenSideChance = 0.45f;

    // --- The raised rim: a small range round the basin, in some of the hollows ---
    public const float RangeChance = 0.85f;
    public const float MinRangeRadius = 46f;
    public const float MaxRangeRadius = 72f;
    public const float MinRangeHeight = 30f;
    public const float MaxRangeHeight = 38f;
    /// <summary>The crest's distance from the outline, and the blocks its outer slope runs for each row of height.</summary>
    public const float MinCrestBlocks = 12f;
    public const float MaxCrestBlocks = 17f;
    public const float RangeRun = 2.2f;
    /// <summary>The share of the height the range already has at the basin's wall.</summary>
    public const float WallShare = 0.2f;
    public const float LowSummit = 0.42f;
    public const float SummitSpacing = 56f;
    public const float GullySpacing = 21f;
    public const float GullyShare = 0.42f;
    public const float BedStep = 4f;
    public const float BedShare = 0.7f;
    /// <summary>The passes: the one the way out crosses, and the saddles that part the rest of the range.</summary>
    public const float PassHalf = 7f;
    public const float PassHeight = 0.05f;
    public const float PassSlope = 27f;
    public const int MinSaddles = 1;
    public const int MaxSaddles = 3;
    public const float MaxSaddleHeight = 0.4f;

    // --- Their feet ---
    public const float MinTalus = 2f;
    public const float MaxTalus = 11f;
    public const float PillarTalus = 3.2f;
    public const float TalusSlope = 0.72f;
    public const float BenchDepth = 14f;
    public const float MaxBench = 13f;

    // --- Fins and towers: rows of upright pillars, close together at the wall and apart toward the tip ---
    public const int MinFins = 5;
    public const int MaxFins = 9;
    public const int MinTowers = 5;
    public const int MaxTowers = 11;
    public const float MinPillar = 2.7f;
    public const float MaxPillar = 5f;
    public const int MaxSlabs = 46;

    // --- The clefts ---
    public const float MinCleftDepth = 27f;
    public const float MaxCleftDepth = 40f;
    /// <summary>Blocks along the ramp for each block it climbs.</summary>
    public const float RampRun = 1.35f;
    /// <summary>The slope of the loose ground round the ramp's head.</summary>
    public const float RampBowlSlope = 0.55f;
    public const float WayRun = 1.55f;
    public const float WayHalf = 2.4f;
    public const float RampHalf = 2.3f;
    public const float MinCleftHalf = 1.5f;
    public const float MaxCleftHalf = 3f;
    public const float MinRoomHalf = 4.2f;
    public const float MaxRoomHalf = 6f;
    public const float RoomLength = 6.5f;
    public const float SlitTopHalf = 1.35f;
    public const float RoomTopHalf = 3.1f;
    /// <summary>How far a cleft's middle wanders sideways on the way up, and how far its walls bulge.</summary>
    public const float LeanBlocks = 4.2f;
    public const float LeanSpacing = 26f;
    public const float LeanRows = 15f;
    public const float FluteBlocks = 3.2f;
    public const float FluteSpacing = 13f;
    public const float FluteRows = 7f;
    /// <summary>The farthest a cleft opens from its line.</summary>
    public const float CleftReach = 12f;
    /// <summary>The clefts that branch off the main one, in the smallest hollow and at most in the widest.</summary>
    public const int MinBranches = 2;
    public const int MaxBranches = 6;
    /// <summary>The least room between a branch's end and the rim.</summary>
    public const float CleftRimGap = 14f;
    /// <summary>The bare ground a rock leaves beside a cleft's line, over its own half width.</summary>
    public const float CleftClearance = 4f;

    // --- What grows in it ---
    public const float ShrubChance = 0.03f;

    // --- Cache ---
    public const int CacheCapacity = 256;
    public const int CacheGenerations = 4;
}
