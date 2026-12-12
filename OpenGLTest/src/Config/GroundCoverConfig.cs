namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the Dynamic world's dense ground cover: the meadow grass fill (<c>MeadowGrass</c>), the
/// flower clumps (<c>MeadowFlowers</c>) and the vines on cliff faces (<c>CliffVineGenerator</c>).
/// Legacy worlds read none of it, so their generation stays frozen.
/// </summary>
public static class GroundCoverConfig
{
    // --- Meadow grass (MeadowGrass, seed offset 261) ---
    // A low-frequency meadow field sets how thick the extra tall grass grows on open grass: a column's
    // share runs from MeadowGrassThin where the field sits at or below MeadowGrassThinAt to
    // MeadowGrassThick at or above MeadowGrassThickAt (smoothstep between), so thick meadows alternate
    // with thinner patches instead of one uniform sprinkle. Wetness scales it from MeadowGrassDryScale
    // (dry climate) to 1 (wet).
    public const float MeadowGrassFrequency = 1f / 56f;
    public const float MeadowGrassThinAt = -0.45f;
    public const float MeadowGrassThickAt = 0.35f;
    public const float MeadowGrassThin = 0.08f;
    public const float MeadowGrassThick = 0.85f;
    public const float MeadowGrassDryScale = 0.6f;

    // --- Flower clumps (MeadowFlowers, seed offsets 262 and 263) ---
    // A low-frequency clump field: flowers grow only where it tops FlowerClumpThreshold, with a column
    // share rising from FlowerClumpEdgeDensity at the clump's rim to FlowerClumpCoreDensity once the
    // field is FlowerClumpRamp above the threshold, so a clump is thick in its middle and frays out.
    public const float FlowerClumpFrequency = 1f / 30f;
    public const float FlowerClumpThreshold = 0.42f;
    public const float FlowerClumpRamp = 0.3f;
    public const float FlowerClumpEdgeDensity = 0.12f;
    public const float FlowerClumpCoreDensity = 0.6f;
    // A second, coarser field picks each clump's one kind, so a clump is one color and a neighbor
    // clump may be another. The kinds are MeadowFlowerKinds, in field order.
    public const float FlowerKindFrequency = 1f / 90f;
    // How far the kind field's raw value spreads over the kinds: the noise rarely leaves +-0.7
    public const float FlowerKindSpread = 0.75f;
    // The meadow flower blocks, one per kind band, each with the scale its clump's column share takes: a
    // sunflower stand (the two-tall plant) and a bed of the large rose (flower) are sparser than a carpet
    // of the small three-headed flowers
    public static readonly (string Block, float DensityScale)[] MeadowFlowerKinds =
        [("poppy", 1f), ("buttercup", 1f), ("sunflower", 0.3f), ("flower", 0.45f), ("cornflower", 1f)];
    // ForestOpenness under which a column grows no flowers, and over which it takes its full share
    public const float FlowerOpennessMin = 0.35f;
    public const float FlowerOpennessFull = 0.6f;

    // --- Cliff vines (CliffVineGenerator) ---
    // A wall-hugging vine strand hangs from the top of a cliff face in the forest, jungle and taiga:
    // the face must drop at least CliffVineMinDrop cells to the column in front of it. Each face
    // column grows a strand with CliffVineChance; its length is hashed in
    // [CliffVineMinLength, CliffVineMaxLength], never past the cliff's foot.
    public const int CliffVineMinDrop = 3;
    public const float CliffVineChance = 0.55f;
    public const int CliffVineMinLength = 2;
    public const int CliffVineMaxLength = 7;
}
