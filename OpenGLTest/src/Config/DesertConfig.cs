namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the Dynamic desert's surface (WorldGen/Desert): the life field that splits it into
/// dead sand seas and lively flowered stretches, the dune ridges of the dead sand, the lively ground
/// cover and red ground, and the bleached skeletons. Legacy worlds read none of it.
/// </summary>
public static class DesertConfig
{
    // --- The life field (DesertZones) ---
    /// <summary>Seed offset of the life noise (audited unused).</summary>
    public const int LifeSeedOffset = 613;
    /// <summary>Frequency of the life noise: a zone is a few hundred blocks across.</summary>
    public const float LifeFrequency = 1f / 520f;
    public const int LifeOctaves = 2;
    /// <summary>The life noise at which life starts to rise from 0 and where it is full.</summary>
    public const float LifeNoiseStart = -0.22f;
    public const float LifeNoiseFull = 0.32f;
    /// <summary>Sand-sea weight (TerrainErg) at and past which life is exactly 0: under the hard core's threshold.</summary>
    public const float ErgDeadWeight = 0.6f;
    /// <summary>Below this life the desert is dead: no plant grows, only bones and skeletons lie on the sand.</summary>
    public const float DeadBelow = 0.12f;
    /// <summary>Life at which the plain desert's sparse clumps reach their full density.</summary>
    public const float ClumpLifeFull = 0.45f;
    /// <summary>Life range over which the lively ground cover, red ground and saguaro groves fade in.</summary>
    public const float LivelyStart = 0.5f;
    public const float LivelyFull = 0.85f;
    /// <summary>Share of their density the tree species with <c>desertLife</c> keep in the plain (not lively) desert.</summary>
    public const float PlainTreeShare = 0.5f;

    // --- Dune ridges (DesertZones.RidgeDelta): transverse ridges over the dead sand outside the sand seas ---
    public const float RidgeWavelength = 62f;
    public const float RidgeStossShare = 0.74f;
    public const float RidgeAmplitude = 9f;
    /// <summary>How far, in blocks, the ridge noise bends a crest line.</summary>
    public const float RidgeWarp = 30f;
    /// <summary>Desert weight range over which the ridges fade in from the desert's edge.</summary>
    public const float RidgeDesertStart = 0.5f;
    public const float RidgeDesertFull = 0.85f;
    /// <summary>Life range over which the ridges flatten out into the lively stretches.</summary>
    public const float RidgeLifeStart = 0.15f;
    public const float RidgeLifeEnd = 0.55f;
    /// <summary>Share of a ridge's windward rise eased (steepening up to a sharp brink) rather than straight.</summary>
    public const float DuneEase = 0.5f;

    // --- Red ground (DesertZones.RedGroundAt) ---
    /// <summary>Life above which the surface turns to red sand, give or take the dither.</summary>
    public const float RedGroundLife = 0.6f;
    /// <summary>Width of the small-scale noise dither on the red ground's edge, so it frays into ragged
    /// tongues instead of following a contour line.</summary>
    public const float RedGroundDither = 0.22f;

    // --- Lively ground cover (DesertFloraGenerator) ---
    /// <summary>Chance a lively column (full lively share) grows a cover plant outside the clumps.</summary>
    public const float LivelyCoverChance = 0.34f;
    /// <summary>Weights of the cover kinds, in order: dry grass, wildflower, shrub, small cactus, barrel cactus, agave.</summary>
    public static readonly float[] LivelyCoverWeights = [0.3f, 0.34f, 0.12f, 0.08f, 0.08f, 0.08f];
    /// <summary>Wildflower patches: one jittered patch center per 2^shift cell, each patch one color.</summary>
    public const int FlowerPatchCellShift = 4;
    /// <summary>Bone chance multiplier on fully dead sand (1 at full life).</summary>
    public const float DeadBonesBoost = 3f;

    // --- Skeletons (DesertSkeletons): a large bleached skeleton lying on dead sand ---
    public const int SkeletonCellShift = 7;
    public const float SkeletonChance = 0.45f;
    public const int SkeletonMinLength = 9;
    public const int SkeletonMaxLength = 13;
    /// <summary>Largest spread of ground height along the spine a skeleton still lies on.</summary>
    public const int SkeletonMaxStep = 2;
}
