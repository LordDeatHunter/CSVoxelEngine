using System;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Frost;

/// <summary>
/// The frozen plains' cracks (Dynamic only): narrow, deep fissures cut into the heightmap by
/// <see cref="TerrainGenerator"/> alongside the ravines, so the far LOD sees them and the column fill strips their
/// walls to bare rock (the cold cliff strata then band them frost stone and permafrost). The network is the edges of a
/// jittered Voronoi partition (<see cref="JitteredCells"/>) looked up at a warped position, so each crack runs in
/// straight-ish segments that kink at angles (zig-zag) and meet at three-way junctions (branching); a mask noise keeps
/// only some edges, so the cracks are finite, and a sparse finer partition adds short side branches. Width and depth
/// vary along a crack, each block jitters the width (jagged walls), and a deep crevasse is the exception. A pure
/// function of (x, z) and the seed with no cross-column write. A crack never comes within
/// <see cref="FrostTerrainConfig.CrackWaterClearance"/> blocks of any water (<see cref="ClearOfWater"/>), so no lake,
/// river, sea or hot spring can drain into one.
/// </summary>
internal static class FrostCracks
{
    private const int CrackSalt = 0x46524352; // "FRCR"
    private const int BranchSalt = 0x46524252; // "FRBR"
    private const int JitterSalt = 0x46524A54; // "FRJT"

    private static FastNoiseLite _warpX = null!;
    private static FastNoiseLite _warpZ = null!;
    private static FastNoiseLite _mask = null!;
    private static FastNoiseLite _depth = null!;

    /// <summary>Rebuilds the noises from the current seed (called by <see cref="FrostTerrain.Reseed"/>).</summary>
    internal static void Reseed()
    {
        _warpX = TerrainNoise.MakeNoise(890, FrostTerrainConfig.CrackWarpFrequency);
        _warpZ = TerrainNoise.MakeNoise(891, FrostTerrainConfig.CrackWarpFrequency);
        _mask = TerrainNoise.MakeNoise(892, FrostTerrainConfig.CrackMaskFrequency);
        _depth = TerrainNoise.MakeNoise(893, FrostTerrainConfig.CrackDepthFrequency);
    }

    /// <summary>
    /// How many blocks the crack network lowers the column (x, z) at frost-plains share <paramref name="crackShare"/>
    /// (<see cref="FrostTerrain.Apply"/>) and cut fade <paramref name="fade"/> (the ravines' shore and surface-water
    /// fade): 0 off every crack, below <see cref="FrostTerrainConfig.CrackStartShare"/> and wherever the fade is 0.
    /// The water clearance is a separate test (<see cref="ClearOfWater"/>), since it reads neighboring columns.
    /// </summary>
    internal static int CutDepth(float x, float z, float crackShare, float fade)
    {
        var presence = MathUtils.SmoothStep(FrostTerrainConfig.CrackStartShare, FrostTerrainConfig.CrackFullShare,
            crackShare) * fade;
        if (presence <= 0f) return 0;

        var wx = x + _warpX.GetNoise(x, z) * FrostTerrainConfig.CrackWarpBlocks;
        var wz = z + _warpZ.GetNoise(x, z) * FrostTerrainConfig.CrackWarpBlocks;
        var mask = _mask.GetNoise(x, z);
        var along = 0.5f + 0.5f * _depth.GetNoise(x, z);
        var jitter = (SplitMix64.Unit(SplitMix64.Hash((int)MathF.Floor(x), (int)MathF.Floor(z),
            WorldGenerationConfig.Seed ^ JitterSalt), 0) - 0.5f) * FrostTerrainConfig.CrackWidthJitter;
        var depth = MathUtils.Lerp(FrostTerrainConfig.CrackMinDepth, FrostTerrainConfig.CrackMaxDepth,
            MathF.Pow(along, FrostTerrainConfig.CrackDepthSkew));

        var cut = 0f;
        if (mask > FrostTerrainConfig.CrackMaskThreshold)
        {
            var width = MathUtils.Lerp(FrostTerrainConfig.CrackMinWidth, FrostTerrainConfig.CrackMaxWidth,
                MathUtils.SmoothStep(-0.6f, 0.6f, _depth.GetNoise(z * 0.7f, x * 0.7f))) + jitter;
            // Taper the crack's ends where the mask closes it
            var open = MathUtils.SmoothStep(FrostTerrainConfig.CrackMaskThreshold,
                FrostTerrainConfig.CrackMaskThreshold + 0.12f, mask);
            cut = Profile(JitteredCells.Nearest(wx, wz, FrostTerrainConfig.CrackCellBlocks, CrackSalt,
                FrostTerrainConfig.CrackJitter).EdgeGap, width * open, depth);
        }
        if (mask > FrostTerrainConfig.BranchMaskThreshold)
        {
            var open = MathUtils.SmoothStep(FrostTerrainConfig.BranchMaskThreshold,
                FrostTerrainConfig.BranchMaskThreshold + 0.1f, mask);
            var branch = Profile(JitteredCells.Nearest(wx, wz, FrostTerrainConfig.BranchCellBlocks, BranchSalt,
                FrostTerrainConfig.CrackJitter).EdgeGap, (FrostTerrainConfig.BranchWidth + jitter) * open,
                depth * FrostTerrainConfig.BranchDepthShare);
            cut = MathF.Max(cut, branch);
        }
        return (int)(cut * presence);
    }

    // A crack's cut at edge gap `gap`: the full depth across its floor, falling off in about a block at the walls
    private static float Profile(float gap, float width, float depth)
    {
        if (width <= 0.5f || gap >= width) return 0f;
        var t = gap / width;
        return depth * (1f - MathUtils.SmoothStep(0.7f, 1f, t));
    }

    /// <summary>
    /// Whether no water stands within <see cref="FrostTerrainConfig.CrackWaterClearance"/> blocks of (x, z): no column of
    /// that square round it holds a water level (sea, lake, river or wetland, <see cref="WaterBodies.WaterLevelAt(float, float)"/>)
    /// and no hot spring's pond meets it (<see cref="HotSpringGenerator.Meets"/>). Reads only pure water fields, never a
    /// column; up to one full water sample per column of the square, so a caller asks only on a column a crack would cut,
    /// and a chunk's columns share their samples through <paramref name="memo"/> (null samples directly).
    /// </summary>
    internal static bool ClearOfWater(int x, int z, CrackWaterMemo? memo)
    {
        const int r = FrostTerrainConfig.CrackWaterClearance;
        if (WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(x - r, z - r, x + r, z + r)) return false;
        // Nearest first, so a crack running at the water's edge is turned down after a sample or two
        for (var d = 0; d <= r; d++)
        for (var dx = -d; dx <= d; dx++)
        for (var dz = -d; dz <= d; dz++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != d) continue;
            var wet = memo?.IsWet(x + dx, z + dz) ?? WaterBodies.WaterLevelAt(x + dx, z + dz) != WaterBodies.NoWater;
            if (wet) return false;
        }
        return true;
    }
}
