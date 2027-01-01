using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// The districts of the scorchlands: a jittered Voronoi (<see cref="JitteredCells"/>, cells of
/// <see cref="ScorchConfig.DistrictBlocks"/>) whose every cell rolls one <see cref="ScorchDistrict"/> kind. A column
/// belongs fully to its nearest cell's kind until it is within <see cref="ScorchConfig.DistrictFade"/> (in
/// <see cref="JitteredCells.Neighbors.EdgeGap"/>) of the next cell, where the two kinds cross-fade to half and half on
/// the shared line, so no district ends in a wall. The province's fade and gates are <see cref="ScorchRelief"/>'s; a
/// district is only a kind. A pure function of position and seed.
/// </summary>
internal static class ScorchDistricts
{
    private const int Salt = 0x53434844; // "SCHD"
    private const int KindCount = 8;

    /// <summary>The two nearest districts' kinds and weights (summing to 1) at (x, z).</summary>
    internal static Blend Sample(float x, float z)
    {
        var cells = JitteredCells.Nearest(x, z, ScorchConfig.DistrictBlocks, Salt, ScorchConfig.DistrictJitter);
        var near = 0.5f + 0.5f * MathUtils.SmoothStep(0f, ScorchConfig.DistrictFade, cells.EdgeGap);
        return new Blend(KindOf(cells.First.Hash), near, KindOf(cells.Second.Hash), 1f - near);
    }

    /// <summary>The kind of the district whose cell holds (x, z), with no blending.</summary>
    internal static ScorchDistrict KindAt(float x, float z) =>
        KindOf(JitteredCells.Nearest(x, z, ScorchConfig.DistrictBlocks, Salt, ScorchConfig.DistrictJitter).First.Hash);

    private static ScorchDistrict KindOf(ulong hash) =>
        (ScorchDistrict)(int)(SplitMix64.Unit(hash, 2) * KindCount * 0.99999f);

    /// <summary>Two districts' kinds and weights at a column.</summary>
    internal readonly record struct Blend(ScorchDistrict Near, float NearWeight, ScorchDistrict Far, float FarWeight)
    {
        /// <summary>The weight of <paramref name="kind"/> here: 0 when neither district is that kind.</summary>
        internal float Of(ScorchDistrict kind) =>
            (Near == kind ? NearWeight : 0f) + (Far == kind ? FarWeight : 0f);
    }
}
