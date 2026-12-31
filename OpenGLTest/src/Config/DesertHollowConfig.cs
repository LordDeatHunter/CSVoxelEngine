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
    /// <summary>The most the land may rise and fall over the whole hollow, and the least it stands over the sea.</summary>
    public const float MaxLandSpread = 28f;
    public const float MinLandAboveSea = 4f;
    public const int LandmarkGap = 4;

    // --- The band: 128 rows from this far under the datum ---
    public const int DatumRow = 100;

    // --- The basin ---
    public const float MinRadius = 58f;
    public const float MaxRadius = 92f;
    public const float Lobing = 0.24f;
    /// <summary>The scallops of the rim: how far the alcoves bite out between the headlands, large and small.</summary>
    public const float ScallopBlocks = 18f;
    public const float ScallopSpacing = 25f;
    public const float NotchBlocks = 7f;
    public const float NotchSpacing = 9f;
    /// <summary>How far outside the rim the land is evened out to the datum, and the most the shape reaches past the lobed
    /// circle.</summary>
    public const float ApronBlocks = 20f;
    public const float LevelBlocks = 5f;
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
    /// <summary>The bare ground a rock leaves beside a cleft's line, over its own half width.</summary>
    public const float CleftClearance = 4f;

    // --- What grows in it ---
    public const float ShrubChance = 0.03f;

    // --- Cache ---
    public const int CacheCapacity = 256;
    public const int CacheGenerations = 4;
}
