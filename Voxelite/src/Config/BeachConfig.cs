namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the wide beaches (<c>WorldGen/Coast/WideBeaches</c>, the <c>Beach</c> biome) and what lies on their sand
/// (<c>BeachProps</c>). Dynamic worlds only. A beach is measured in inland units: the ocean weight turned back into the
/// straight ramp of the continent noise, 0 on the coast line, positive inland and negative out to sea. One unit is some
/// 200 to 300 blocks, by how steeply the continent falls there.
/// </summary>
public static class BeachConfig
{
    /// <summary>Whether wide beaches generate (<c>VOXEL_WORLDGEN_OFF=WideBeaches</c> switches them off).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("WideBeaches");

    // Seed offsets of the beaches' noises, clear of every other worldgen channel
    public const int StretchSeedOffset = 801;
    public const int EdgeSeedOffset = 802;
    public const int DuneSeedOffset = 803;
    public const int GroveSeedOffset = 804;

    // --- Where: a low-frequency noise along the coast. From StretchStart (none) to StretchFull the beach widens, so a
    // stretch opens out of the narrow shore and closes into it again. Cold coasts and the volcanic province have none:
    // the beach fades out as the cold ramp climbs to ColdFadeEnd and the province to ProvinceFadeEnd ---
    public const float StretchFrequency = 1f / 900f;
    public const float StretchStart = -0.05f;
    public const float StretchFull = 0.1f;

    /// <summary>How far the edge noise pushes a fading strength about, so a stretch's ends come out uneven.</summary>
    public const float EndRaggedness = 1.4f;

    public const float ColdFadeEnd = 0.3f;
    public const float ProvinceFadeEnd = 0.3f;

    // ... and as the land's relief (highland, cordillera or tableland mask, whichever is largest) climbs over this span
    public const float UplandStart = 0.3f;
    public const float UplandEnd = 0.9f;

    // --- How far inland: Reach units at full strength, more or less EdgeRaggedness of it by the edge noise (a broad
    // octave and a finer one), so the line toward the land wanders. The sand's biome weight crosses its line within
    // EdgeFade either side, and the land climbs back to its own height from BackStart of the way to it to BackSlope
    // behind it. Reach at its widest plus BackSlope stays under the 0.397 units at which the ocean weight ends ---
    public const float Reach = 0.265f;
    public const float EdgeRaggedness = 0.17f;
    public const float EdgeFrequency = 1f / 48f;
    public const float EdgeFade = 0.025f;
    public const float BackSlope = 0.085f;
    public const float BackStart = 0.65f;

    // --- The profile: ShoreLevel over the sea on the coast line, Rise more at the inland edge, and low soft dunes up to
    // DuneHeight on the back of the beach (from DuneStart to DuneFull of the way in). Past the line the sand drops
    // WaterlineDrop within WaterlineWidth units, so the water begins there, and out to sea the floor falls SeaSlope
    // blocks a unit and gives way to the sea's own floor from ShallowEnd to SeaBlendEnd units out ---
    public const float ShoreLevel = 0.3f;
    public const float Rise = 3.1f;
    public const float DuneHeight = 2.2f;
    public const float DuneFrequency = 1f / 27f;
    public const float DuneStart = 0.4f;
    public const float DuneFull = 0.75f;
    public const float WaterlineDrop = 1.35f;
    public const float WaterlineWidth = 0.02f;
    public const float SeaSlope = 15f;
    public const float ShallowEnd = 0.1f;
    public const float SeaBlendEnd = 0.3f;

    // Only low land is leveled: the beach yields as the land it would replace climbs from LowlandStart to LowlandEnd
    // over the sea, so a hill by the coast stands out of the sand instead of being sliced
    public const float LowlandStart = 22f;
    public const float LowlandEnd = 48f;

    // Palm groves (the trees' worldgen.beachGroves): none under GroveStart of their noise, full from GroveFull
    public const float GroveFrequency = 1f / 38f;
    public const float GroveStart = -0.05f;
    public const float GroveFull = 0.45f;

    // --- What lies on the sand (BeachProps): each chance is a column's own, thinned by the litter's and the tufts' patches
    // (none under the start of their noise, full from its end). At the tide line (sand level with the sea) TideChance; above
    // it DryChance; from GrassHeight over the sea fronds under the palms and tufts up to MaxPropChance ---
    public const float MaxPropChance = 0.2f;
    public const float TideChance = 0.09f;
    public const float DryChance = 0.016f;
    public const float FrondChance = 0.012f;
    public const int GrassHeight = 2;
    public const float LitterStart = -0.55f;
    public const float LitterFull = 0.4f;
    public const float TuftStart = -0.1f;
    public const float TuftFull = 0.65f;

    /// <summary>The share of the tufts that are sea oats.</summary>
    public const float OatsShare = 0.38f;

    /// <summary>Relative weights at the tide line: seaweed, scallop, driftwood, starfish, spiral shell, stones, conch.</summary>
    public static readonly float[] TideWeights = [5f, 3f, 2f, 2f, 2f, 1.5f, 0.7f];

    /// <summary>Relative weights on the dry sand: scallop, spiral shell, driftwood, stones.</summary>
    public static readonly float[] DryWeights = [2.5f, 2f, 1.5f, 2f];

    /// <summary>How far out <c>/locate beach</c> searches, and the grid it searches on.</summary>
    public const int LocateBlocks = 6000;
    public const int LocateStep = 24;

    // A beach column higher than this over the sea is not sand but the land biome behind the beach
    public const int SandTop = 9;
    // Sand this deep over the rock
    public const int SandDepth = 5;
}
