namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the frozen wasteland's own land shape (<c>WorldGen/Frost/</c>, Dynamic worlds only): rough frost-heaved
/// plains crossed by cracks, spiky ranges of jagged peaks and blocky massifs of stepped, sheer-faced terraces, mixed as
/// sub-zones of the Frozen biome by a zone noise and faded out toward its neighbors by the frost weight.
/// </summary>
public static class FrostTerrainConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("FrostTerrain");

    // --- Frost weight: 0 at the Frozen line on both climate ramps (the cold ramp's ColdBiomeMinCold, the dry ramp's
    // 0.5), full this far inside, so the shape fades in across the frozen side of the border and never reaches taiga ---
    public const float ColdFull = 0.95f;
    public const float DryFull = 0.85f;

    // --- Zones: one low-frequency noise; plains where |n| is small, spiky ranges where it is high, blocky massifs where
    // it is low, each faded in across ZoneStart..ZoneEnd, so a spiky range and a massif always meet through plains ---
    public const float ZoneFrequency = 0.0015f;
    public const float ZoneStart = 0.16f;
    public const float ZoneEnd = 0.42f;

    // --- Rough plains: broad frost-heaved swells and low pressure ridges in place of the arid flats ---
    public const float PlainFrequency = 0.018f;
    public const float PlainAmplitude = 4.5f;
    public const float HeaveFrequency = 0.035f;
    public const float HeaveAmplitude = 1.8f;
    // The plains' roughness left on a mountain zone's slopes
    public const float PlainOnMountainShare = 0.35f;

    // --- Spiky ranges: ridged octaves squared into knife ridges and pointed horns ---
    public const float SpikeFrequency = 0.0062f;
    public const float SpikeHeight = 96f;
    public const float SpikePower = 1.5f;
    public const float SpikeWarpFrequency = 0.012f;
    public const float SpikeWarpBlocks = 9f;
    // The range's height varies along it by a broad envelope, EnvelopeMin..1 of SpikeHeight
    public const float EnvelopeFrequency = 0.0045f;
    public const float EnvelopeMin = 0.45f;
    // Crests over this share of the zone's full height are bare rock (the strata band them)
    public const float SpikeBareShare = 0.32f;

    // --- Blocky massifs: a broad lump terraced into tall steps with sheer risers, broken into chunky Voronoi blocks
    // that each sit some steps up ---
    public const float BlockyFrequency = 0.0075f;
    public const float BlockyHeight = 46f;
    public const float BlockyStep = 8f;
    public const float BlockyRiserStart = 0.8f;
    public const int BlockCellBlocks = 30;
    public const float BlockCellJitter = 0.85f;
    public const int BlockMaxExtraSteps = 2;

    // --- Cracks: a warped jittered-Voronoi network of narrow fissures on the plains, a sparse finer branch network ---
    public const int CrackCellBlocks = 38;
    public const int BranchCellBlocks = 15;
    public const float CrackJitter = 0.9f;
    // Zig-zag: the cell lookup position is warped by this many blocks at this frequency
    public const float CrackWarpFrequency = 0.06f;
    public const float CrackWarpBlocks = 3.2f;
    // Which edges crack: the mask noise must exceed the threshold (main) or the branch threshold (fine)
    public const float CrackMaskFrequency = 0.018f;
    public const float CrackMaskThreshold = -0.05f;
    public const float BranchMaskThreshold = 0.3f;
    // Width (the Voronoi edge gap, about twice the half-width in blocks) varies along a crack, and each block jitters it
    public const float CrackMinWidth = 1.5f;
    public const float CrackMaxWidth = 3.4f;
    public const float BranchWidth = 1.3f;
    public const float CrackWidthJitter = 0.6f;
    // Depth varies along a crack MinDepth..MaxDepth (skewed shallow, so a deep crevasse is the exception)
    public const float CrackDepthFrequency = 0.03f;
    public const float CrackMinDepth = 4f;
    public const float CrackMaxDepth = 24f;
    public const float CrackDepthSkew = 1.6f;
    public const float BranchDepthShare = 0.55f;
    // Cracks need the frost-plains share over this to start, full at CrackFullShare
    public const float CrackStartShare = 0.45f;
    public const float CrackFullShare = 0.85f;
    // No crack within this many blocks of any surface water, sea or hot spring, so none can drain a water body
    public const int CrackWaterClearance = 4;
}
