namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the black-powder minerals' deposits: the saltpeter crust and the magnetite pebble piles of the caves
/// (<see cref="VoxelEngine.WorldGen.Caves.CaveMinerals"/>) and the sulfur of the scorchlands and hell
/// (<see cref="VoxelEngine.WorldGen.Features.SulfurDeposits"/>; a hot spring's sulfur floor is the spring's own,
/// <see cref="WorldFeatureConfig"/>). Lattice values are 0..1; a deposit starts at its "from" value and is full at its
/// "full" one, so most of the ground lies under the first and holds none.
/// </summary>
public static class MineralConfig
{
    /// <summary>Feature flags (<see cref="WorldgenSwitches"/>): the cave saltpeter, the deep magnetite piles and the
    /// scorchlands' and hell's sulfur. A hot spring's sulfur floor rides on <see cref="WorldFeatureConfig.HotSpringsEnabled"/>.</summary>
    public static readonly bool SaltpeterEnabled = WorldgenSwitches.IsOn("Saltpeter");
    public static readonly bool MagnetiteEnabled = WorldgenSwitches.IsOn("Magnetite");
    public static readonly bool SulfurEnabled = WorldgenSwitches.IsOn("Sulfur");

    // --- Saltpeter crust (the caves under the dry biomes) ---

    /// <summary>Blocks under its column's top before a cave face can wear saltpeter: none at a cave mouth.</summary>
    public const int SaltpeterMinDepth = 4;

    /// <summary>Spacing of the lattice the patches follow, blocks: a patch is several blocks wide.</summary>
    public const float SaltpeterPatchSpacing = 11f;

    /// <summary>The lattice value a patch starts at and the one it is solid from: a minority of the cave faces.</summary>
    public const float SaltpeterPatchFrom = 0.64f;
    public const float SaltpeterPatchFull = 0.76f;

    // --- Magnetite pebble piles (the deep caves) ---

    /// <summary>Blocks under its column's top before a cave floor can hold magnetite: the deep caves only.</summary>
    public const int MagnetiteMinDepth = 40;

    /// <summary>Spacing of the lattice the batches follow, blocks.</summary>
    public const float MagnetiteClusterSpacing = 22f;

    /// <summary>The lattice value batches start at and the one they are thickest from.</summary>
    public const float MagnetiteClusterFrom = 0.66f;
    public const float MagnetiteClusterFull = 0.8f;

    /// <summary>The share of floor cells holding a pile at the heart of a batch: far more than the surface scatter.</summary>
    public const float MagnetitePileChance = 0.3f;

    /// <summary>The fewest stones a natural pile holds (it holds up to the pile's <c>stackMax</c>).</summary>
    public const int MagnetiteMinStones = 3;

    // --- Sulfur (the scorchlands' crusts and mounds, hell's pockets) ---

    /// <summary>Frequency of the scorchlands' sulfur patch noise.</summary>
    public const float SulfurPatchFrequency = 0.045f;

    /// <summary>The patch noise (-1..1) over which a Charred column's top is sulfur crust, and over which it grows a
    /// mound, a cell or two over the crust; the threshold falls by <see cref="SulfurLavaShift"/> beside lava.</summary>
    public const float SulfurCrustThreshold = 0.8f;
    public const float SulfurMoundThreshold = 0.9f;

    /// <summary>How far the thresholds fall on a column within <see cref="SulfurLavaReach"/> columns of a lava pool.</summary>
    public const float SulfurLavaShift = 0.3f;
    public const int SulfurLavaReach = 3;

    /// <summary>The chance a column within <see cref="SulfurLavaReach"/> of lava, outside every patch, still wears a crust.</summary>
    public const float SulfurLavaRimChance = 0.3f;

    /// <summary>Spacing of the lattice hell's sulfur pockets follow, and the value a pocket starts at and is solid from.</summary>
    public const float HellSulfurSpacing = 7f;
    public const float HellSulfurFrom = 0.74f;
    public const float HellSulfurFull = 0.8f;

    /// <summary>How far the hell pockets' "from" value falls on a cell at its layer's lava (fading over
    /// <see cref="WorldGenerationConfig.VulcaniteLavaReachBlocks"/> rows), so the pockets gather by the pools.</summary>
    public const float HellSulfurLavaShift = 0.08f;
}
