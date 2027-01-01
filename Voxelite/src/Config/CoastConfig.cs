namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the Dynamic coasts (<c>WorldGen/Coast</c>): which shore a stretch of coast wears
/// (<c>CoastShores</c>: sand, gravel, rock, low cliffs, grass, mud, ice) and the small rock and islet
/// features standing in the shallow water just off it (<c>CoastFeatures</c>). Legacy worlds read none of it.
/// </summary>
public static class CoastConfig
{
    // --- Shore kinds (CoastShores) ---
    // A column is a shore column when its folded ocean weight lies in [ShoreWeightStart, ShoreWeightEnd]:
    // from the land just behind the shore-band line (OceanShoreWeight) to the shallow water off it. Only those
    // columns sample the shore noise and the land climate.
    public const float ShoreWeightStart = 0.22f;
    public const float ShoreWeightEnd = 0.62f;
    // The shore noise runs along the coast: one value per stretch picks the kind out of the biome's table,
    // and a fine jitter noise of ShoreJitter breaks the borders between two kinds into ragged patches.
    public const float ShoreFrequency = 1f / 260f;
    public const float ShoreJitterFrequency = 1f / 9f;
    public const float ShoreJitter = 0.035f;
    // A shore column standing more than ShoreDryReach above the sea is hillside, not shore: it wears its
    // land biome's own top (grass, sand, frozen soil) instead of the beach material.
    public const int ShoreDryReach = 3;

    // --- Low cliffs (CoastShores.WithCliff) ---
    // Only low shore walls of a few blocks: tall and undercut sea cliffs, headland arches and sea caves are
    // separate, larger landforms and not part of the shore kinds.
    // On a Cliff stretch the land is held up at a cliff top until CliffEdgeWeight and dropped to
    // CliffFootDepth under the sea past it, so the coast is a wall straight into the water. The top rises
    // in from the land side across CliffRiseStart..CliffEdgeWeight (it never digs the land behind) and
    // stands CliffMinHeight..CliffMaxHeight over the sea, varied by the height noise. The strength fades in
    // and out across CliffFade of the shore noise at both ends of the stretch, so a cliff tapers into the
    // beach beside it instead of ending in a wall.
    public const float CliffEdgeWeight = 0.42f;
    public const float CliffEdgeJitter = 0.02f;
    public const float CliffRiseStart = 0.26f;
    public const int CliffMinHeight = 3;
    public const int CliffMaxHeight = 7;
    public const float CliffHeightFrequency = 1f / 40f;
    public const int CliffFootDepth = 3;
    public const float CliffFade = 0.04f;

    // --- Coastal features (CoastFeatures) ---
    // One site per 2^FeatureCellShift-block cell at most, kept with FeatureChance times the regional
    // mask: a low-frequency noise from FeatureRegionStart (none) to FeatureRegionEnd (full chance), so
    // whole stretches have none and others a cluster. A site stands only in sea-level water
    // FeatureMinDepth..FeatureMaxDepth deep with a folded ocean weight at most FeatureMaxOceanWeight, so
    // always in the shallow band off land, never mid-ocean. Margin keeps a whole feature in its cell.
    public const int FeatureCellShift = 5;
    public const float FeatureChance = 0.75f;
    public const float FeatureRegionFrequency = 1f / 700f;
    public const float FeatureRegionStart = -0.25f;
    public const float FeatureRegionEnd = 0.25f;
    public const int FeatureMinDepth = 1;
    public const int FeatureMaxDepth = 8;
    public const float FeatureMaxOceanWeight = 0.6f;
    public const int FeatureMargin = 11;
    public const int FeatureCacheCapacity = 4096;
    public const int FeatureCacheGenerations = 4;

    // Sea stack: a pillar of StackMinRadius..StackMaxRadius tapering by StackTaper toward its top, which
    // stands StackMinTop..StackMaxTop over the sea, under a cap StackCapOverhang wider whose rim hangs
    // drips of up to StackDripMax cells (one column in StackDripChance).
    public const float StackMinRadius = 1.6f;
    public const float StackMaxRadius = 3.2f;
    public const float StackTaper = 0.35f;
    public const int StackMinTop = 6;
    public const int StackMaxTop = 12;
    public const float StackCapOverhang = 1.3f;
    public const int StackCapThickness = 2;
    public const int StackDripMax = 3;
    public const float StackDripChance = 0.55f;

    // Arch: two legs ArchMinHalfSpan..ArchMaxHalfSpan from the middle, ArchMinHalfWidth..ArchMaxHalfWidth
    // thick, ArchLegWidth wide, joined over a half-ellipse opening ArchMinClearance..ArchMaxClearance tall by a
    // span only ArchMinSpanThickness..ArchMaxSpanThickness thick, so the opening reads as a gate a boat or a
    // swimmer passes through, not a hole in a block. Drips hang from its roof but leave ArchDripClearance.
    public const int ArchMinHalfSpan = 4;
    public const int ArchMaxHalfSpan = 7;
    public const float ArchMinHalfWidth = 1.2f;
    public const float ArchMaxHalfWidth = 2.2f;
    public const int ArchMinClearance = 4;
    public const int ArchMaxClearance = 6;
    public const int ArchMinSpanThickness = 2;
    public const int ArchMaxSpanThickness = 3;
    public const int ArchLegWidth = 2;
    public const int ArchDripClearance = 3;

    // Skerries: SkerryMinRocks..SkerryMaxRocks low rock mounds strewn within SkerrySpread, each
    // SkerryMinRadius..SkerryMaxRadius across, topping SkerryMinTop..SkerryMaxTop around the waterline.
    public const int SkerryMinRocks = 3;
    public const int SkerryMaxRocks = 7;
    public const float SkerrySpread = 7f;
    public const float SkerryMinRadius = 1.1f;
    public const float SkerryMaxRadius = 2.6f;
    public const int SkerryMinTop = -1;
    public const int SkerryMaxTop = 2;

    // Islet: a low dome IsletMinRadius..IsletMaxRadius across, rising IsletMinRise..IsletMaxRise over the
    // sea, its outline wobbled by IsletWobble; dry grass takes a tuft in IsletTuftChance of its cells.
    public const float IsletMinRadius = 3.5f;
    public const float IsletMaxRadius = 7f;
    public const int IsletMinRise = 1;
    public const int IsletMaxRise = 3;
    public const float IsletWobble = 0.25f;
    public const float IsletTuftChance = 0.3f;

    /// <summary>The highest a feature writes over the sea: the tallest top plus a snow cell.</summary>
    public const int FeatureMaxReach = StackMaxTop + 2;
}
