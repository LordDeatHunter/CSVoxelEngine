namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the cliff prows (<c>WorldGen/Prows/</c>, Dynamic worlds only): large tongues of rock growing out of a mountain
/// wall, their grassy top running on nearly level from the land behind to a blunt tip far over the drop, their underside
/// sweeping back down to the foot of the wall over a deep shaded hollow. The big cousin of the anomalies' overhang ledges.
/// Changing a cell size, a seed offset or a shape number re-lays every prow of an existing seed.
/// </summary>
public static class CliffProwConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("CliffProw");

    // --- Seed offsets and salt (audited unused) ---
    public const int OutlineSeedOffset = 831;
    public const int FluteSeedOffset = 832;
    public const int TopSeedOffset = 833;
    /// <summary>The candidate hash salt ("PROW").</summary>
    public const int Salt = 0x50524F57;

    // --- Where: one candidate per cell, stood on the best wall edge found in it ---
    public const int CellBlocks = 320;
    /// <summary>A root stays this far off its cell's edges, so two prows rarely crowd one wall.</summary>
    public const int CellMargin = 28;
    public const float Chance = 0.9f;
    /// <summary>No prow within this many blocks of the origin spawn.</summary>
    public const int SpawnClearRadius = 448;
    /// <summary>The land is read on a grid of this step; a cell whose coarse samples (every <see cref="CoarseSteps"/> grid
    /// steps) spread less than <see cref="MinDrop"/> holds no wall and is given up at once.</summary>
    public const int GridStep = 16;
    public const int CoarseSteps = 3;
    public const float MinDrop = 32f;
    /// <summary>The headings tried at a grid point, and how many of the best edges of a cell are looked at closely.</summary>
    public const int Headings = 16;
    public const int EdgeTries = 10;
    /// <summary>The root stands this high over the sea at least, and low enough that its top keeps its turf: under the rock
    /// line on ordinary land, under the bare heights of a craggy range on one.</summary>
    public const int MinRootAboveSea = 30;
    public const float RockLineMargin = 3f;
    public const float RangeTopMargin = 4f;
    /// <summary>Extra score of an edge whose tip hangs over water.</summary>
    public const float WaterScore = 24f;
    public const int LandmarkGap = 24;
    public const int FunkySampleBlocks = 12;
    /// <summary>The footprint is checked for paths, water and room every this many blocks.</summary>
    public const int SampleStep = 5;

    // --- What a wall must offer ---
    /// <summary>Open air (blocks) under the middle of the tip's half, and under any part of it.</summary>
    public const float MinGapUnderTip = 20f;
    public const float MinGapAnywhere = 5f;
    /// <summary>How far the land close beside the inner half, and far beyond the tip, lies under its top.</summary>
    public const float MinProudBeside = 13f;
    public const float MinProudFarOff = 16f;
    /// <summary>A prow sticks out into the open: from <see cref="OpenFrom"/> of its reach to the tip, all land within
    /// <see cref="OpenBlocks"/> of it on both sides and past the tip lies this far under its top, so it stands against sky,
    /// water or a valley. Looked at every <see cref="OpenStep"/> blocks.</summary>
    public const float MinOpenDrop = 22f;
    public const float OpenFrom = 0.5f;
    public const int OpenBlocks = 60;
    public const int OpenStep = 12;
    /// <summary>What a block of that drop is worth in an edge's rank beside the drop of the wall itself, up to the most that
    /// still counts, and the share of it the coarse grid must show for an edge to be looked at.</summary>
    public const float OpenScore = 1.5f;
    public const float MaxOpenScored = 60f;
    public const float CoarseOpenShare = 0.5f;
    public const float CoarseReach = 56f;
    /// <summary>How much the land right behind the root may lie under or over the prow's top.</summary>
    public const float MaxLandUnderRoot = 6f;
    public const float MaxLandOverRoot = 11f;
    /// <summary>The most a path may be lifted where the rock lies right on it (one step up); higher over it, it passes through
    /// or under the rock. A site that would lift one further is turned down.</summary>
    public const int MaxPathLift = 1;
    /// <summary>The land behind the root is searched for paths this densely.</summary>
    public const int PathStep = 3;

    // --- Shape ---
    /// <summary>How far the tip reaches out from the wall's edge; a prow with no room is tried again
    /// <see cref="ShrinkStep"/> shorter, down to the least reach.</summary>
    public const float MinReach = 42f;
    public const float MaxReach = 76f;
    public const float ShrinkStep = 0.82f;
    /// <summary>Half the width at the root as a share of the reach, and at the tip in blocks.</summary>
    public const float MinRootShare = 0.28f;
    public const float MaxRootShare = 0.4f;
    /// <summary>The widest half a prow may be at the root: skylight reaches 15 blocks in under it from either side, so a wider
    /// one would be pitch black in the middle.</summary>
    public const float MaxRootHalfWidth = 18f;
    /// <summary>Deeper under the roof than this (blocks from the open side) the belly hangs lower the deeper it goes, by the
    /// square of the way at this rate, so the rock fills what the light no longer reaches.</summary>
    public const float LitDepth = 7f;
    public const float KeelRate = 0.4f;
    public const float MinTipHalfWidth = 4.5f;
    public const float MaxTipHalfWidth = 8f;
    /// <summary>The flare at the root: how much wider it meets the wall, and over how many blocks it does.</summary>
    public const float FlareBlocks = 11f;
    public const float FlareLength = 20f;
    /// <summary>The climb of the top toward the tip (negative: it droops) and how far the tip bends off its heading.</summary>
    public const float MinRise = -0.12f;
    public const float MaxRise = 0.1f;
    public const float MaxBend = 9f;
    /// <summary>The rock at the tip (blocks thick) and the power of the curve the underside sweeps back to the foot in: the
    /// higher, the deeper the hollow.</summary>
    public const float MinTipThickness = 6f;
    public const float MaxTipThickness = 9f;
    public const float MinSweep = 1.35f;
    public const float MaxSweep = 2.1f;
    /// <summary>The highest a wall's foot may lie under the root (a band holds 128 cells).</summary>
    public const float MinFootDepth = 26f;
    public const float MaxFootDepth = 104f;
    /// <summary>How much of the thickness the sides lose against the middle: the sides stand sheer, the belly hangs.</summary>
    public const float SideCut = 0.5f;
    /// <summary>How far behind the edge the top still evens out the land it grows from.</summary>
    public const float BackBlocks = 14f;

    // --- Trees ---
    /// <summary>The share of the trees that stay on the top, so it reads as an open meadow, and none past this share of the
    /// reach.</summary>
    public const float TreeKeep = 0.35f;
    public const float TreelessFrom = 0.72f;

    // --- Roughness ---
    /// <summary>The ragged outline (blocks in and out) and the vertical flutes down the sides and the belly.</summary>
    public const float OutlineBlocks = 3.4f;
    public const float OutlineFrequency = 1f / 26f;
    public const float FluteBlocks = 1.5f;
    public const float BellyFluteBlocks = 2.6f;
    /// <summary>The thickness (blocks) from which the belly is as rough as it gets; thinner rock is smoother.</summary>
    public const float FullRoughThickness = 30f;
    public const float FluteFrequency = 1f / 7f;
    public const float TopBlocks = 1.6f;
    public const float TopFrequency = 1f / 22f;

    // --- What passes under or through ---
    /// <summary>Room kept over a range's ledge path that runs under or through the rock, and over water under a prow.</summary>
    public const int PathHeadroom = 6;
    public const int WaterHeadroom = 5;
    /// <summary>A slit lower than this between the belly and the ground is closed.</summary>
    public const int LeastGap = 3;
    public const int LeastThickness = 3;

    // --- Cache ---
    public const int CacheCapacity = 512;
    public const int CacheGenerations = 4;
}
