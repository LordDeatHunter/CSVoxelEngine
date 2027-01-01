namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the scattered cave dressing (<see cref="VoxelEngine.WorldGen.Caves.CaveDressing"/>): the cobwebs strung in
/// cave corners, the clay pots standing in hoards on the floors, the vines hanging near the surface, the loam (dirt and
/// grass) the shallow caves of grassy land wear, the ice regions of the frozen caves, and in a Dynamic world the glow
/// mushroom patches and the tall cave formations.
/// </summary>
public static class CaveLifeConfig
{
    /// <summary>Whether worldgen dresses the caves at all.</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("CaveLife");

    // --- Cobwebs ---

    /// <summary>Blocks under its column's top before a cave corner can hold a web: none at a cave mouth.</summary>
    public const int WebMinDepth = 12;

    /// <summary>Spacing of the lattice the web clusters follow, blocks: webs come in batches this size.</summary>
    public const float WebClusterSpacing = 28f;

    /// <summary>The cluster value webs start at and the one they are thickest from (0..1); most of the caves lie
    /// under the first and hold none.</summary>
    public const float WebClusterFrom = 0.6f;
    public const float WebClusterFull = 0.8f;

    /// <summary>The share of corner cells webbed at the heart of a cluster.</summary>
    public const float WebChance = 0.4f;

    // --- Pots (the breakables) ---

    /// <summary>Blocks under its column's top before a cave floor can hold a pot: none at a cave mouth.</summary>
    public const int PotMinDepth = 16;

    /// <summary>Spacing of the lattice the pot hoards follow, blocks: pots stand in groups, far apart.</summary>
    public const float PotClusterSpacing = 36f;

    /// <summary>The cluster value pots start at and the one they are thickest from (0..1); most of the caves lie
    /// under the first and hold none.</summary>
    public const float PotClusterFrom = 0.7f;
    public const float PotClusterFull = 0.85f;

    /// <summary>The share of floor cells against a wall that hold a pot at the heart of a hoard.</summary>
    public const float PotChance = 0.3f;

    /// <summary>A floor cell out in the open holds a pot this much less often than one against a wall.</summary>
    public const float PotOpenFloorShare = 0.2f;

    /// <summary>One pot in this many is a tall urn.</summary>
    public const int UrnRate = 4;

    // --- Hanging vines ---

    /// <summary>How far under its column's top a ceiling can still hang a vine, blocks.</summary>
    public const int VineMaxDepth = 24;

    /// <summary>One ceiling cell in this many hangs a vine (a jungle column: <see cref="VineJungleRate"/>).</summary>
    public const int VineRate = 7;
    public const int VineJungleRate = 4;

    /// <summary>The longest vine, cells.</summary>
    public const int VineMaxLength = 6;

    // --- Loam caves ---

    /// <summary>How far under its column's top a grassy column's cave faces are loam, blocks, plus a per-column
    /// jitter of up to <see cref="LoamDepthJitter"/> so the lower edge is ragged.</summary>
    public const int LoamDepth = 26;
    public const int LoamDepthJitter = 6;

    /// <summary>One loam face cell in this many is mossy cobblestone.</summary>
    public const int LoamAccentRate = 14;

    /// <summary>Spacing of the lattice the lush pockets follow, and the share of grass floor cells that grow a plant
    /// outside a pocket and at the heart of one.</summary>
    public const float LushSpacing = 20f;
    public const float PlantChance = 0.12f;
    public const float LushPlantChance = 0.6f;

    /// <summary>One plant in this many is a glow fern.</summary>
    public const int GlowFernRate = 9;

    // --- Ice regions ---

    /// <summary>Spacing of the lattice the frozen caves' ice regions follow, blocks, and the value a region starts
    /// at (0..1): about a third of the frozen caves are iced.</summary>
    public const float IceRegionSpacing = 30f;
    public const float IceRegionFrom = 0.56f;

    // --- Glow mushroom patches (GlowMushroomPatches, Dynamic only) ---

    /// <summary>The 3D cells patch centers are hashed in, blocks across and high: at most one patch per cell, its
    /// center kept a radius in from the cell's sides so a patch never needs a neighbor cell.</summary>
    public const int MushroomPatchCellBlocks = 32;
    public const int MushroomPatchCellHeight = 16;

    /// <summary>A patch's horizontal radius range, and the height it reaches above and below its center, blocks: a
    /// floor farther above or below the center is not covered.</summary>
    public const float MushroomPatchMinRadius = 3f;
    public const float MushroomPatchMaxRadius = 8f;
    public const float MushroomPatchReachY = 6f;

    /// <summary>The share of floor cells at a patch's heart that grow a mushroom, between these two per patch; it
    /// thins toward none at the rim.</summary>
    public const float MushroomPatchMinDensity = 0.5f;
    public const float MushroomPatchMaxDensity = 0.95f;

    /// <summary>The share of patch cells that hold a patch, by the cave biome of the floor: fungal caves the most,
    /// plain caves near water (a pool source within <see cref="MushroomPatchDampReach"/>) and seldom elsewhere
    /// (<see cref="MushroomPatchDryShare"/>), crystal and echo
    /// caves rarely and the magma-touched deep never.</summary>
    public const float MushroomPatchFungalShare = 0.85f;
    public const float MushroomPatchDampShare = 0.5f;
    public const float MushroomPatchDryShare = 0.02f;
    public const float MushroomPatchRareShare = 0.06f;
    public const float MushroomPatchDampReach = 32f;

    // --- Tall cave formations (CaveFormationChains, Dynamic only) ---

    /// <summary>The longest stalactite or stalagmite, cells.</summary>
    public const int FormationMaxLength = 6;

    /// <summary>Air cells a formation always leaves open between ceiling and floor, so a passage stays walkable; a
    /// room no taller than this grows none.</summary>
    public const int FormationHeadroom = 2;

    /// <summary>Spacing of the lattice formation clusters follow, blocks, and the value they start at and are
    /// thickest from (0..1): the caves between clusters are nearly bare.</summary>
    public const float FormationClusterSpacing = 18f;
    public const float FormationClusterFrom = 0.5f;
    public const float FormationClusterFull = 0.75f;

    /// <summary>The share of ceiling and floor cells that root a formation at a cluster's heart, and away from
    /// every cluster.</summary>
    public const float FormationClusterChance = 0.16f;
    public const float FormationLoneChance = 0.004f;

    /// <summary>A formation's length grows with this power of a roll, times the room's room for it: most are
    /// short, a few reach down most of the free height.</summary>
    public const float FormationLengthPower = 1.6f;

    /// <summary>The share of stalactites that drip a stalagmite under them.</summary>
    public const float FormationDripShare = 0.6f;

    /// <summary>The share of stalactites in a cluster that meet the floor as a column, and the room heights (air
    /// cells from floor to ceiling) a column fills.</summary>
    public const float FormationColumnShare = 0.18f;
    public const int FormationColumnMinHeight = 4;
    public const int FormationColumnMaxHeight = 2 * FormationMaxLength;
}
