using System;
using VoxelEngine.Core;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>The underground jungle's noises: the warp of its outline, its terraced floor, its water, roof, thickets and
/// bright sections. Pure functions of (x, z) and the seed.</summary>
internal static class UnderJungleField
{
    /// <summary>No cell of the land or its ground lies under this row.</summary>
    internal const int LowestY = (int)(UnderJungleConfig.FloorY - UnderJungleConfig.FloorSwell) - UnderJungleConfig.TerraceStep
                                 - UnderJungleConfig.MaxWaterDepth - 14;

    private static FastNoiseLite _warp = null!, _fine = null!, _level = null!, _cliff = null!, _bump = null!, _mound = null!,
        _roof = null!, _river = null!, _pool = null!, _bright = null!, _moss = null!, _thicket = null!;

    static UnderJungleField() => Reseed();

    /// <summary>Rebuilds the noises from the world seed; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void Reseed()
    {
        const int at = UnderJungleConfig.SeedOffset;
        _warp = TerrainNoise.MakeNoise(at, UnderJungleConfig.WarpFrequency);
        _fine = TerrainNoise.MakeNoise(at + 1, UnderJungleConfig.FineWarpFrequency);
        _level = TerrainNoise.MakeNoise(at + 2, UnderJungleConfig.FloorFrequency);
        _cliff = TerrainNoise.MakeNoise(at + 3, UnderJungleConfig.CliffFrequency);
        _bump = TerrainNoise.MakeNoise(at + 4, UnderJungleConfig.BumpFrequency);
        _mound = TerrainNoise.MakeNoise(at + 5, UnderJungleConfig.MoundFrequency);
        _roof = TerrainNoise.MakeNoise(at + 6, UnderJungleConfig.RoofFrequency, octaves: 2);
        _river = TerrainNoise.MakeNoise(at + 7, UnderJungleConfig.RiverFrequency);
        _pool = TerrainNoise.MakeNoise(at + 8, UnderJungleConfig.PoolFrequency);
        _bright = TerrainNoise.MakeNoise(at + 9, UnderJungleConfig.BrightFrequency);
        _moss = TerrainNoise.MakeNoise(at + 10, UnderJungleConfig.MossFrequency, octaves: 2);
        _thicket = TerrainNoise.MakeNoise(at + 11, UnderJungleConfig.ThicketFrequency);
    }

    /// <summary>Where the outline reads the column (<paramref name="x"/>, <paramref name="z"/>) from, and the fine warp's
    /// own noise there (-1..1).</summary>
    internal static void Warp(float x, float z, out float warpedX, out float warpedZ, out float fine)
    {
        fine = _fine.GetNoise(x, z);
        warpedX = x + _warp.GetNoise(x, z) * UnderJungleConfig.WarpReach + fine * UnderJungleConfig.FineWarpReach;
        warpedZ = z + _warp.GetNoise(x + 4096f, z - 4096f) * UnderJungleConfig.WarpReach
                    + _fine.GetNoise(x - 4096f, z + 4096f) * UnderJungleConfig.FineWarpReach;
    }

    /// <summary>The floor's smooth height, before its terraces.</summary>
    internal static float Level(int x, int z) =>
        UnderJungleConfig.FloorY + UnderJungleConfig.FloorSwell * _level.GetNoise(x, z);

    /// <summary>
    /// The terraced floor at a column whose smooth height is <paramref name="level"/>: flat steps joined by gentle ramps,
    /// by cliffs where the cliff noise runs high or water is near (<paramref name="inHall"/>, <paramref name="byWater"/>,
    /// 0..1). <paramref name="waterLevel"/> is the flat height water stands at, which changes only where the terrace does.
    /// </summary>
    internal static float Terrace(int x, int z, float level, float inHall, float byWater, out int waterLevel)
    {
        const int step = UnderJungleConfig.TerraceStep;
        var steps = level / step;
        var under = MathF.Floor(steps);
        var part = steps - under;
        waterLevel = ((int)under + (part >= UnderJungleConfig.TerraceEdge ? 1 : 0)) * step;

        var cliff = MathUtils.SmoothStep(UnderJungleConfig.CliffFrom, UnderJungleConfig.CliffTo, _cliff.GetNoise(x, z)) * inHall;
        var share = MathUtils.Lerp(UnderJungleConfig.RampShare, UnderJungleConfig.CliffShare, MathF.Max(cliff, byWater));
        return step * (under + MathUtils.Clamp01((part - UnderJungleConfig.TerraceEdge) / share + 0.5f));
    }

    /// <summary>Whether a column of this smooth height lies on or by the ramp from one terrace to the next.</summary>
    internal static bool OnClimb(float level)
    {
        var steps = level / UnderJungleConfig.TerraceStep;
        return MathF.Abs(steps - MathF.Floor(steps) - UnderJungleConfig.TerraceEdge) < 0.5f * UnderJungleConfig.RampShare + 0.06f;
    }

    /// <summary>The bumps, mounds and hollows on the terraces, blocks.</summary>
    internal static float Relief(int x, int z, float fine)
    {
        var mound = _mound.GetNoise(x, z);
        var over = MathF.Abs(mound) - UnderJungleConfig.MoundFrom;
        var hill = over > 0f ? over * UnderJungleConfig.MoundHeight * (mound > 0f ? 1f : -0.6f) : 0f;
        return hill + UnderJungleConfig.BumpHeight * (_bump.GetNoise(x, z) + 0.3f * fine);
    }

    internal static float Roof(int x, int z) => _roof.GetNoise(x, z);
    internal static float River(int x, int z) => _river.GetNoise(x, z);
    internal static float Pool(int x, int z) => _pool.GetNoise(x, z);
    internal static float Moss(int x, int z) => _moss.GetNoise(x, z);

    /// <summary>How far a column lies in a bright section, 0..1.</summary>
    internal static float Bright(int x, int z) =>
        MathUtils.SmoothStep(UnderJungleConfig.BrightFrom, UnderJungleConfig.BrightTo, _bright.GetNoise(x, z));

    /// <summary>Whether the caves under the floor may break through it here.</summary>
    internal static bool IsBurrowed(int x, int z) => _cliff.GetNoise(x + 4096f, z) > UnderJungleConfig.BurrowFrom;

    /// <summary>How far a column lies in a thicket, 0..1.</summary>
    internal static float Thicket(int x, int z) => MathUtils.SmoothStep(0.25f, 0.6f, _thicket.GetNoise(x, z));
}
