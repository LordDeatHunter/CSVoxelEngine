namespace VoxelEngine.Config;

/// <summary>
/// The foot shelves' knobs (<c>WorldGen/Uplands/FootShelves</c>, Dynamic worlds only): small flat grass shelves standing a
/// few blocks over the land, walled with boulders on one side and stepped down one block at a time on the others. Common
/// round the foot of the craggy ranges, now and then elsewhere. Changing a cell size or a shape number re-lays every shelf
/// of an existing seed.
/// </summary>
public static class FootShelfConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("FootShelves");

    // --- Where ---

    /// <summary>Side of a candidate cell (blocks): at most one shelf per cell; neighbors may overlap, the higher top
    /// standing on the lower.</summary>
    public const int CellBlocks = 50;
    /// <summary>Chance a cell within <see cref="NearBlocks"/> of a craggy range's foot has a shelf, and anywhere else.</summary>
    public const float NearChance = 0.9f;
    public const float FarChance = 0.035f;
    public const float NearBlocks = 100f;
    /// <summary>How far (blocks) inside a range's foot a shelf may still stand: on its apron, never on its wall.</summary>
    public const float ApronBlocks = 28f;
    public const float SpawnClearRadius = 384f;
    /// <summary>Blocks kept clear between a shelf and a rock tower or a wild massif.</summary>
    public const float LandmarkGap = 8f;
    /// <summary>How far (blocks) past the outline the land must still be dry grass land, for the steps down to it.</summary>
    public const float FootBlocks = 14f;
    /// <summary>The least <c>WaterBodies.RiverClearance</c> on a shelf: it never narrows a river's channel or banks.</summary>
    public const float MinRiverClearance = 0.6f;

    // --- Shape ---
    public const float MinRadius = 9f;
    public const float MaxRadius = 21f;
    /// <summary>The farthest share of the radius the outline's lobes push in or out.</summary>
    public const float Lobing = 0.24f;
    /// <summary>The flat top's height over the ground at its middle.</summary>
    public const float MinRise = 4f;
    public const float MaxRise = 8f;
    /// <summary>The widest spread of the ground round the outline, and the tallest wall a sloping foot may give.</summary>
    public const float MaxGroundSpread = 17f;
    public const float MaxWall = 15f;

    /// <summary>Half the angle the boulder wall takes of the outline (a third to half of it in all), and how far its
    /// middle may turn off straight downhill.</summary>
    public const float MinWallHalfAngle = 1.05f;
    public const float MaxWallHalfAngle = 1.5f;
    public const float WallTurn = 0.6f;
    /// <summary>The angle over which the wall runs down into the grassy steps.</summary>
    public const float WallEndAngle = 0.35f;

    /// <summary>Fall (blocks per block) of the grassy sides, under one so every step is a single block, and of the wall.</summary>
    public const float SkirtGrade = 0.5f;
    public const float WallGrade = 2.6f;
    /// <summary>How far (blocks) the wall's boulders bulge out of the outline or sit back from it, how uneven their tops
    /// are, and the size of one.</summary>
    public const float BoulderBulge = 2.8f;
    public const float BoulderDrop = 4f;
    public const float BoulderPeriod = 3.7f;
    /// <summary>The bare rock lip on top of the wall (blocks), from place to place.</summary>
    public const float WallLip = 2.2f;

    // --- Cache ---
    public const int CacheCapacity = 4096;
    public const int CacheGenerations = 4;
}
