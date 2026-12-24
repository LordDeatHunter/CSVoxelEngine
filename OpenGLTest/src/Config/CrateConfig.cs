namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the crates worldgen leaves underground: the lone crates and small stacks on cave floors
/// (<see cref="VoxelEngine.WorldGen.Caves.CaveCrates"/>) and the raw ore crates of the abandoned outposts
/// (<see cref="VoxelEngine.WorldGen.Outposts.OutpostCrates"/>).
/// </summary>
public static class CrateConfig
{
    /// <summary>Whether worldgen leaves crates at all (Dynamic worlds only).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("Crates");

    // --- Cave floors ---

    /// <summary>Blocks under its column's top before a cave floor can hold a crate: none at a cave mouth.</summary>
    public const int CaveMinDepth = 20;

    /// <summary>The share of cave floor cells against a wall that hold a crate: lone finds, far rarer than the pots'
    /// hoards.</summary>
    public const float CaveChance = 0.012f;

    /// <summary>How many times likelier a crate is in a chunk within <see cref="OutpostNearRadius"/> blocks of an
    /// abandoned outpost's center: the miners' leavings thin out into the caves round their camp.</summary>
    public const float OutpostNearBoost = 4f;
    public const int OutpostNearRadius = 56;

    /// <summary>The share of crates with a second one stacked on them (where the cave is high enough), and of
    /// crates that can stand open whose lid lies askew.</summary>
    public const float StackChance = 0.2f;
    public const float AjarChance = 0.3f;

    /// <summary>Depths under the column's top from which the mix turns to the middle and the deep one: tool and
    /// reinforced crates take a growing share, supplies a shrinking one.</summary>
    public const int MidDepth = 48;
    public const int DeepDepth = 110;

    // --- Abandoned outposts ---

    /// <summary>The share of the floor cells round a hall's inner props that hold an ore crate.</summary>
    public const float HallOreChance = 0.16f;

    /// <summary>How far from the hall's center a prop still gathers crates round its foot, cells per axis.</summary>
    public const int HallPropReach = 4;

    /// <summary>The share of a gallery's bays (the step after each timber frame) with an ore crate against a wall.</summary>
    public const float GalleryOreChance = 0.14f;

    /// <summary>The share of an outpost's ore crates that hold its own ore, and the share of the rest that hold
    /// coal (the others another ore of the depth).</summary>
    public const float SiteOreShare = 0.6f;
    public const float CoalShare = 0.6f;

    /// <summary>The share of ore crates filled only to the rim (about half a heaped one's ore).</summary>
    public const float LowHeapShare = 0.4f;
}
