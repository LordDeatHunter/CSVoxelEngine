namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the jungle groves (<see cref="VoxelEngine.WorldGen.Caves.JungleGroves"/>): wide forested caverns deep
/// under the jungle, below its tube caves.
/// </summary>
public static class JungleGroveConfig
{
    /// <summary>Whether worldgen digs groves at all (Dynamic worlds only).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("JungleGrove");

    /// <summary>Groves are decided per 2^shift-block cell (256): each cell rolls <see cref="Chance"/> for one, kept
    /// only where the land over it is jungle.</summary>
    public const int CellShift = 8;
    public const float Chance = 0.85f;

    /// <summary>How far a grove's center keeps from its cell's edges, blocks.</summary>
    public const int CellMargin = 56;

    /// <summary>The cavern's radius along x, its second axis as a share of the first, its height over the center,
    /// and the floor's depth under the center as a share of that height: wide and low.</summary>
    public const float MinRadius = 28f;
    public const float MaxRadius = 44f;
    public const float MinAspect = 0.7f;
    public const float MaxAspect = 1f;
    public const float MinHeight = 16f;
    public const float MaxHeight = 22f;
    public const float FloorShare = 0.3f;

    /// <summary>The lattice that warps the cavern's shell and how far it moves the wall, as a share of the radii.</summary>
    public const float WarpSpacing = 11f;
    public const float WarpAmplitude = 0.14f;

    /// <summary>How far under the ground the cavern's center lies, blocks: below the jungle's tube caves.</summary>
    public const int MinDepth = 76;
    public const int MaxDepth = 120;

    /// <summary>The rock kept between its floor and the barrier.</summary>
    public const int BarrierMargin = 40;

    /// <summary>How far past the shell the rock is overgrown, as a share of the radii, and one overgrown cell in this
    /// many glows (glow moss).</summary>
    public const float WallShare = 0.16f;
    public const int WallGlowRate = 9;

    /// <summary>The pond: its radius, blocks, and how far from the center it may lie as a share of the radii.</summary>
    public const int MinPondRadius = 4;
    public const int MaxPondRadius = 7;
    public const float PondOffsetShare = 0.45f;

    /// <summary>The share of floor cells that grow a plant, one plant in this many a glow fern, and one floor cell in
    /// this many glow moss instead of grass.</summary>
    public const float PlantChance = 0.42f;
    public const int GlowFernRate = 7;
    public const int FloorGlowRate = 36;

    /// <summary>One roof cell in this many hangs a vine, of up to this many cells.</summary>
    public const int VineRate = 4;
    public const int VineMaxLength = 9;

    /// <summary>Trees root one per square of this many columns, with this chance, each growing inside its own square.</summary>
    public const int TreeCell = 12;
    public const float TreeChance = 0.7f;

    /// <summary>The way in: a ramp winding down round a vertical axis from the ground over the grove to its floor, the
    /// axis this share of the smaller radius out from the center at a hashed angle. Its floor circles the axis this far
    /// out and sinks this many blocks a turn (a walkable slope), the tube this wide either side of that circle and this
    /// many cells high. A grove whose axis column is water, or whose axis misses the cavern's floor, has none.</summary>
    public const float RampOffsetShare = 0.45f;
    public const float RampRadius = 5.5f;
    public const int RampPitch = 9;
    public const float RampHalfWidth = 1.8f;
    public const int RampClearance = 3;

    /// <summary>How far from its center a grove can write, blocks.</summary>
    public const int Reach = (int)(MaxRadius * (1f + WarpAmplitude + WallShare)) + 2;

    /// <summary>How many rings of cells <c>/locate grove</c> searches round the asker's.</summary>
    public const int LocateRings = 8;
}
