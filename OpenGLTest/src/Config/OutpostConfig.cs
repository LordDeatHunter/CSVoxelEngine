namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the abandoned cave outposts (<see cref="VoxelEngine.WorldGen.Outposts.OutpostSites"/>): where they sit, how
/// big the carved hall is, its huts, and the mine galleries that leave it and bridge the caves they cross.
/// </summary>
public static class OutpostConfig
{
    /// <summary>Whether worldgen builds outposts at all (Dynamic worlds only).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("Outpost");

    /// <summary>Outposts are decided per 2^shift-block cell (256): each cell rolls <see cref="Chance"/> for one.</summary>
    public const int CellShift = 8;

    /// <summary>The share of cells that try an outpost; some tries fail on a shallow column, a volcano or a spider den.</summary>
    public const float Chance = 0.65f;

    /// <summary>How far an outpost's center keeps from its cell's edges, blocks.</summary>
    public const int CellMargin = 48;

    /// <summary>The hall's radius along x, its second axis as a share of the first, and its height over the center
    /// and floor depth under it as shares of the radius (the spider den's shape, roomier and lower).</summary>
    public const float MinRadius = 12f;
    public const float MaxRadius = 18f;
    public const float MinAspect = 0.75f;
    public const float MaxAspect = 1f;
    public const float HeightShare = 0.55f;
    public const float FloorShare = 0.35f;

    /// <summary>The lattice that warps the hall's shell and how far it moves the wall, as a share of the radii.</summary>
    public const float WarpSpacing = 9f;
    public const float WarpAmplitude = 0.12f;

    /// <summary>Blocks of ground kept over the hall's roof, how far under that an outpost may sink, and the rock kept
    /// between its floor and the barrier.</summary>
    public const int Cover = 20;
    public const int DepthRange = 150;
    public const int BarrierMargin = 60;

    /// <summary>How near a spider den's center an outpost refuses to stand, blocks (horizontal and vertical).</summary>
    public const int DenClearance = 64;

    /// <summary>The hall's timber props stand on a grid this many cells apart.</summary>
    public const int PostGrid = 6;

    /// <summary>The chance a hall cell near the shell holds a cobweb, and a prop's foot a standing lantern.</summary>
    public const float HallWebChance = 0.06f;
    public const float HallLanternChance = 0.4f;

    /// <summary>How many huts stand in a hall.</summary>
    public const int MinHuts = 2;
    public const int MaxHuts = 3;

    /// <summary>The chance each of the four ways out of the hall has a gallery (two at least), and its length past the
    /// hall's wall, blocks.</summary>
    public const float GalleryChance = 0.7f;
    public const int MinGalleryLength = 24;
    public const int MaxGalleryLength = 56;

    /// <summary>A gallery's timber frame stands every this many blocks, a lantern hangs under every
    /// <see cref="LanternEveryFrames"/>th, and this share of its roof cells holds a cobweb.</summary>
    public const int FrameStep = 5;

    /// <summary>How many cells high a gallery is dug, and so how far its frame's posts and lintel beam reach: the
    /// lintel is the top row, a hanging lantern the row under it.</summary>
    public const int GalleryHeight = 4;
    public const int LanternEveryFrames = 3;
    public const float GalleryWebChance = 0.08f;

    /// <summary>The deepest gap a bridge's frame still stands a prop into, blocks: over a deeper one the bridge hangs free.</summary>
    public const int MaxPillarDrop = 14;

    /// <summary>The shortest and longest rope an outpost hangs, cells, and the chance a gallery's first bridge has one
    /// off its side.</summary>
    public const int MinRopeDrop = 4;
    public const int MaxRopeDrop = 48;
    public const float SideRopeChance = 0.6f;

    /// <summary>The chance a gallery that ends in rock holds a chest at its face.</summary>
    public const float DeadEndChestChance = 0.5f;

    /// <summary>The worm cracks off the hall's wall (a hall in solid rock is otherwise met only through its galleries):
    /// how many (one per diagonal at most, between the galleries), how long and wide, how much a crack's heading wanders
    /// each block and how far it may drift from the diagonal it left on (radians, so it never swings round into a gallery),
    /// and the steepest it climbs or sinks.</summary>
    public const int MinCracks = 2;
    public const int MaxCracks = 4;
    public const int MinCrackLength = 22;
    public const int MaxCrackLength = 44;
    public const float MinCrackRadius = 1.3f;
    public const float MaxCrackRadius = 1.8f;
    public const float CrackYawWander = 0.1f;
    public const float CrackMaxDrift = 0.45f;
    public const float CrackMaxPitch = 0.3f;
    /// <summary>How far out toward the hall's wall a crack starts, as a share of its radii: inside the floor's edge, so it
    /// opens off the hall wherever the flat floor cuts the oval.</summary>
    public const float CrackStartShare = 0.55f;

    /// <summary>How far from its center an outpost can write, blocks: the hall, its longest gallery and a rope off its end.</summary>
    public const int Reach = (int)(MaxRadius * (1f + WarpAmplitude)) + MaxGalleryLength + 6;

    /// <summary>How many rings of cells <c>/locate outpost</c> searches round the asker's.</summary>
    public const int LocateRings = 6;
}
