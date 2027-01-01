namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the worldgen anomalies (<c>WorldGen/Anomalies/</c>, Dynamic worlds only): the old-alpha oddities scattered
/// over the temperate, cold, dry, jungle and coastal land outside the Charred province. One candidate per
/// <see cref="CellBlocks"/> cell; the biome and relief at its center pick one of the kinds (floating islands, giant
/// overhangs, skinny pillars, sky needles, sinkholes, slot canyons with their natural bridges, mushroom rocks and hollow
/// hills), each a single big form.
/// </summary>
public static class AnomalyConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("Anomaly");

    // --- Sites: one candidate per CellBlocks cell, rolled with Chance, kept CellMargin off the cell's edges ---
    public const int CellBlocks = 176;
    public const float Chance = 1f;
    public const int CellMargin = 40;
    // The kind's form is tried at the cell's center and at up to this many spots of it in all, the first whose ground
    // holds it kept (a ledge needs a slope, a slot a hill, a hollow hill level ground)
    public const int SpotTries = 6;
    // No anomaly reaches within this many blocks of the origin (the spawn and its fixtures)
    public const int SpawnClearRadius = 288;
    // Every form tops out at least this far under the terrain ceiling
    public const int CeilingClearance = 6;
    // A center on land with more ocean weight than this is a coast site (floating islands, sea needles, overhangs)
    public const float CoastOceanWeight = 0.12f;
    // A coast site over the sea needs the floor at most this deep under the sea
    public const int CoastMaxDepth = 14;
    // The pure air steps from the open sky a hollow may reach before the cleanup fills it (the lit air under an island
    // and inside a hollow hill stays open)
    public const int OpenAirDepth = 24;
    // A site's box keeps clear of the funky terrain, sampled on a grid of this step
    public const int FunkySampleBlocks = 8;
    // ...and stays this many blocks clear of every spire cluster's and mega arch's box, so the landmarks stay apart
    public const int LandmarkGap = 48;
    public const int CacheCapacity = 512;
    public const int CacheGenerations = 4;

    // --- Floating islands: one big island and up to two smaller ones, grass-topped earth over a rock keel ---
    public const float IslandMinRadius = 8f;
    public const float IslandMaxRadius = 15f;
    public const float IslandSatelliteShare = 0.55f;
    public const float IslandMinHover = 12f;
    public const float IslandMaxHover = 30f;
    public const float IslandDomeShare = 0.35f;
    public const float IslandMinKeelShare = 1.1f;
    public const float IslandMaxKeelShare = 1.9f;
    public const float IslandSpread = 26f;

    // --- Giant overhangs: one thick grassy slab cantilevered off a slope, its back buried in the hill ---
    public const float LedgeMinHalfLength = 12f;
    public const float LedgeMaxHalfLength = 20f;
    public const float LedgeMinHalfWidth = 6f;
    public const float LedgeMaxHalfWidth = 10f;
    public const float LedgeMinHalfThickness = 2f;
    public const float LedgeMaxHalfThickness = 3.5f;
    public const float LedgeMinPitch = 0.04f;
    public const float LedgeMaxPitch = 0.2f;
    public const float LedgeJag = 0.3f;
    // The slope the ledge needs: the ground drops at least this much over its half length
    public const float LedgeMinDrop = 7f;
    // The least air under the ledge's front
    public const int LedgeMinGap = 4;

    // --- Skinny pillars: a cluster of sheer, near-straight dirt-and-stone posts ---
    public const int PillarMinCount = 4;
    public const int PillarMaxCount = 9;
    public const float PillarSpread = 22f;
    public const float PillarMinRadius = 1.3f;
    public const float PillarMaxRadius = 2.6f;
    public const int PillarMinHeight = 16;
    public const int PillarMaxHeight = 42;

    // --- Sky needles: a tall stone needle and up to two lesser ones, rising far over everything round them ---
    public const int NeedleMinHeight = 60;
    public const int NeedleMaxHeight = 118;
    public const float NeedleMinRadius = 3.5f;
    public const float NeedleMaxRadius = 6.5f;
    public const float NeedleSpread = 18f;
    public const float NeedleMaxLeanShare = 0.12f;

    // --- Sinkholes: a sheer collapsed shaft punched deep into flat-ish ground, with a ledge spiraling part way round ---
    public const float SinkholeMinRadius = 6f;
    public const float SinkholeMaxRadius = 12f;
    public const float SinkholeMinDepth = 32f;
    public const float SinkholeMaxDepth = 62f;
    public const float SinkholeWallWobble = 0.18f;
    // The ledge: a shelf this many blocks wide down the wall, from this share of the depth over half the circle
    public const float SinkholeLedgeWidth = 2.5f;
    public const float SinkholeLedgeShare = 0.45f;
    // The ground round the mouth slumps this deep out to this many radii
    public const float SinkholeSlumpDepth = 3f;
    public const float SinkholeSlumpRadii = 1.5f;
    // The floor never sinks under this y
    public const int SinkholeMinFloorY = -48;
    // The floor rises over its lowest level in mounds this high, one per this many blocks, and in rubble this high
    // banked against the wall from this share of the radius out
    public const float SinkholeMoundHeight = 2.6f;
    public const float SinkholeMoundBlocks = 4.5f;
    public const float SinkholeRubbleHeight = 2.5f;
    public const float SinkholeRubbleFrom = 0.6f;
    // A desert sinkhole's rock is sandstone this many blocks past its wall and this deep under its floor
    public const float SinkholeShellThickness = 3f;
    public const int SinkholeShellDepth = 4;

    // --- Slot canyons: a narrow winding slot cut clean through a hill, ending at the ground on both sides ---
    public const float SlotMinLength = 70f;
    public const float SlotMaxLength = 120f;
    public const float SlotMinHalfWidth = 1.2f;
    public const float SlotMaxHalfWidth = 2.6f;
    public const float SlotWander = 6f;
    // The hill the slot splits stands at least this high over the slot's two ends
    public const float SlotMinHill = 10f;
    // A share of slots hold a natural bridge across them, the bridge's underside at least this high over the floor
    public const float SlotBridgeChance = 0.65f;
    public const int SlotBridgeHeadroom = 6;

    // --- Mushroom rocks: a narrow stem under a wide flat cap, alone or in a small group ---
    public const int MushroomMinCount = 1;
    public const int MushroomMaxCount = 4;
    public const float MushroomSpread = 20f;
    public const float MushroomMinStemRadius = 1.6f;
    public const float MushroomMaxStemRadius = 3f;
    public const int MushroomMinStemHeight = 7;
    public const int MushroomMaxStemHeight = 16;
    public const float MushroomMinCapRadius = 5.5f;
    public const float MushroomMaxCapRadius = 10f;

    // --- Hollow hills: a domed grassy hill with a hall inside, lit by an oculus in the roof and a doorway ---
    public const float HollowMinRadius = 14f;
    public const float HollowMaxRadius = 20f;
    public const float HollowMinHeightShare = 0.55f;
    public const float HollowMaxHeightShare = 0.7f;
    public const float HollowShell = 3.5f;
    // The oculus spans this share of the hall's radius (so no corner of the hall is far from the shaft of daylight)
    public const float HollowSkylightShare = 0.4f;
    public const float HollowDoorHalfWidth = 2f;
    public const int HollowDoorHeight = 5;
    // The ground under the hill spreads at most this much (the hall's floor is leveled up to its highest ground)
    public const int HollowMaxGroundSpread = 5;
}
