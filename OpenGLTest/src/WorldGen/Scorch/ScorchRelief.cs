using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// The heightmap half of the shattered scorchlands, folded into each Charred column by
/// <see cref="TerrainGenerator.Compute"/> after the ravines and canyons: on top of the district's own anomaly
/// (<see cref="ScorchDistricts"/>) every column also takes the province-wide sparse fissures, craters, sinkholes and
/// glass scars, so almost no stretch is plain. Every term is scaled by the column's <see cref="ScorchStrength"/>, so it
/// is exactly the identity off the scorchlands. The terms:
/// <list type="bullet">
/// <item><b>Fissures</b>: a warped ridged-noise network of cracks <see cref="ScorchConfig.FissureMinDepth"/>..
/// <see cref="ScorchConfig.FissureMaxDepth"/> deep with flat floors, steep walls and heaved lips, a finer second network
/// in the Fissured district; a deep enough floor under the lava noise holds one cell of lava.</item>
/// <item><b>Shattered plateaus</b>: the ground broken into Voronoi blocks (<see cref="JitteredCells"/>), each lifted or
/// sunk and tilted on its own, with cracks between them.</item>
/// <item><b>Craters</b> (<see cref="ScorchCraters"/>) and <b>sinkholes</b> (<see cref="ScorchSinkholes"/>).</item>
/// <item><b>Upthrust ridges</b>: crests along a noise's zero line, a sheer scarp on one side, a long back slope on the
/// other, the crest broken into teeth.</item>
/// <item><b>Ash dunes</b>: long asymmetric ash swells, and <b>glass scars</b>: thin obsidian streaks.</item>
/// </list>
/// Lava stands only in a cut whose walls rise over it, and the fill plugs any lava cell that could still spill with
/// obsidian (<see cref="Features.LavaPoolCrust.HoldsLava"/>), so generated lava is always contained.
/// </summary>
internal static class ScorchRelief
{
    private const int PlateauSalt = 0x53435054; // "SCPT"
    private const int ToothSalt = 0x5343544F; // "SCTO"
    // Fissure lava and sinkholes need the column wrecked at least this much (their walls must stand)
    private const float LavaMinStrength = 0.75f;

    private static FastNoiseLite _fissure = null!;
    private static FastNoiseLite _fissureFine = null!;
    private static FastNoiseLite _warpX = null!;
    private static FastNoiseLite _warpZ = null!;
    private static FastNoiseLite _depth = null!;
    private static FastNoiseLite _lava = null!;
    private static FastNoiseLite _ridge = null!;
    private static FastNoiseLite _dune = null!;
    private static FastNoiseLite _scar = null!;
    private static FastNoiseLite _scarMask = null!;
    private static float _duneCos, _duneSin;

    static ScorchRelief() => Reseed();

    /// <summary>Rebuilds the noises from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        _fissure = TerrainNoise.MakeNoise(401, ScorchConfig.FissureFrequency);
        _fissureFine = TerrainNoise.MakeNoise(402, ScorchConfig.FissureFineFrequency);
        _warpX = TerrainNoise.MakeNoise(403, ScorchConfig.FissureWarpFrequency);
        _warpZ = TerrainNoise.MakeNoise(404, ScorchConfig.FissureWarpFrequency);
        _depth = TerrainNoise.MakeNoise(405, ScorchConfig.FissureLavaFrequency * 1.7f);
        _lava = TerrainNoise.MakeNoise(406, ScorchConfig.FissureLavaFrequency);
        _ridge = TerrainNoise.MakeNoise(407, ScorchConfig.RidgeFrequency);
        _dune = TerrainNoise.MakeNoise(408, ScorchConfig.DuneFrequency);
        _scar = TerrainNoise.MakeNoise(409, ScorchConfig.ScarFrequency);
        _scarMask = TerrainNoise.MakeNoise(410, ScorchConfig.ScarMaskFrequency);
        var wind = SplitMix64.Unit(SplitMix64.Hash(0, 0, WorldGenerationConfig.Seed ^ 0x53434457), 0) * MathF.Tau;
        (_duneSin, _duneCos) = MathF.SinCos(wind);
    }

    /// <summary>
    /// Reshapes one column of <paramref name="strength"/> &gt; 0 from its <paramref name="height"/> (ravines and canyons
    /// cut): the new height, a raised <paramref name="bed"/> under a lift, the lava a fissure floor or a sinkhole pool
    /// holds (<paramref name="waterLevel"/> and <paramref name="lava"/>, its bed then the floor) and the cover it wears.
    /// The column keeps its soil: a cut or a lift shows the province's own cinder over its rock, never stripped stone
    /// (which would wear the bare rock's salt patches).
    /// </summary>
    internal static ScorchSurface Apply(float x, float z, float strength, ref int height, ref int bed, ref int waterLevel,
        ref bool lava)
    {
        var start = (float)height;
        var shaped = Shape(x, z, strength, start, out var lavaLevel, out var surface);
        shaped = MathF.Min(shaped, WorldGenerationConfig.DynamicReliefCeilingHeight - ScorchConfig.CeilingClearance);
        var top = (int)MathF.Floor(shaped);
        if (top > start && top > bed) bed = top;
        height = top;
        if (lavaLevel == TerrainGenerator.NoWater || lavaLevel <= top) return surface;
        bed = top;
        waterLevel = lavaLevel;
        lava = true;
        return ScorchSurface.None;
    }

    /// <summary>The scorched ground height at a column from scratch (the land height reshaped at the column's own
    /// strength), for a site that stands on it. Several noise reads: cache the answer.</summary>
    internal static float GroundAt(float x, float z)
    {
        var land = TerrainGenerator.LandHeightAt(x, z);
        var strength = ScorchStrength.At(x, z);
        return strength <= 0f ? land : Shape(x, z, strength, land, out _, out _);
    }

    // The column's new height (unclamped), the lava level it holds (NoWater for none) and its cover
    private static float Shape(float x, float z, float strength, float height, out int lavaLevel, out ScorchSurface surface)
    {
        var districts = ScorchDistricts.Sample(x, z);
        surface = ScorchSurface.None;
        var wx = x + _warpX.GetNoise(x, z) * ScorchConfig.FissureWarpBlocks;
        var wz = z + _warpZ.GetNoise(x, z) * ScorchConfig.FissureWarpBlocks;

        var offset = 0f;
        var dunes = districts.Of(ScorchDistrict.Dunes);
        if (dunes > 0f)
        {
            offset += dunes * Dune(x, z);
            if (dunes * strength > 0.35f) surface = ScorchSurface.Ash;
        }
        var shattered = districts.Of(ScorchDistrict.Shattered);
        if (shattered > 0f) offset += shattered * Plateau(x, z);
        var ridged = districts.Of(ScorchDistrict.Ridged);
        if (ridged > 0f) offset += ridged * Ridge(x, z, wx, wz);
        offset += ScorchCraters.OffsetAt(x, z, out var glass);
        if (glass) surface = ScorchSurface.Glass;

        var fissured = districts.Of(ScorchDistrict.Fissured);
        var cut = Fissure(wx, wz, fissured, out var core, out var lip);
        offset += lip;
        var shaped = height + strength * (offset - cut);

        lavaLevel = TerrainGenerator.NoWater;
        var fullCut = strength * cut;
        if (strength >= LavaMinStrength && core && fullCut >= ScorchConfig.FissureLavaMinDepth
            && _lava.GetNoise(x, z) > ScorchConfig.FissureLavaThreshold)
        {
            shaped = MathF.Floor(shaped);
            lavaLevel = (int)shaped + 1;
        }

        if (ScorchSinkholes.Shape(x, z, strength, ref shaped, out var poolLevel))
        {
            if (poolLevel != TerrainGenerator.NoWater) lavaLevel = poolLevel;
            else if (lavaLevel != TerrainGenerator.NoWater && lavaLevel > shaped + 1) lavaLevel = TerrainGenerator.NoWater;
        }

        if (surface == ScorchSurface.None && fullCut < 1f && Scar(x, z) && strength > 0.3f) surface = ScorchSurface.Glass;
        return shaped;
    }

    // The fissure networks' cut at warped (wx, wz): the main network everywhere at SparseFissure of its depth and full
    // where the Fissured district rules, the fine one only there. core marks a column in a crack's flat floor; lip is
    // the heaved ground along the edges
    private static float Fissure(float wx, float wz, float fissured, out bool core, out float lip)
    {
        var presence = fissured + ScorchConfig.SparseFissure * (1f - fissured);
        var depth = MathUtils.Lerp(ScorchConfig.FissureMinDepth, ScorchConfig.FissureMaxDepth,
            0.5f + 0.5f * _depth.GetNoise(wx, wz)) * presence;
        var t = MathF.Abs(_fissure.GetNoise(wx, wz)) / ScorchConfig.FissureWidth;
        var cut = depth * (1f - MathUtils.SmoothStep(0.55f, 1f, t));
        core = t < 0.5f;
        lip = ScorchConfig.FissureLipHeight * presence * (1f - MathUtils.SmoothStep(1f, 3f, t)) * (t >= 1f ? 1f : t);
        if (fissured <= 0f) return cut;

        var tf = MathF.Abs(_fissureFine.GetNoise(wx, wz)) / ScorchConfig.FissureFineWidth;
        var fine = depth * ScorchConfig.FissureFineDepthShare * fissured * (1f - MathUtils.SmoothStep(0.55f, 1f, tf));
        if (fine > cut)
        {
            core = tf < 0.5f && fissured >= 0.99f;
            cut = fine;
        }
        return cut;
    }

    // A shattered plateau block's offset: its own lift and tilt, cut down into a crack along its edges
    private static float Plateau(float x, float z)
    {
        var cells = JitteredCells.Nearest(x, z, ScorchConfig.PlateauBlocks, PlateauSalt, ScorchConfig.PlateauJitter);
        var gap = cells.EdgeGap;
        if (gap < ScorchConfig.PlateauCrackWidth)
            return -ScorchConfig.PlateauCrackDepth * MathF.Sqrt(1f - gap / ScorchConfig.PlateauCrackWidth);
        var cell = cells.First;
        var lift = MathUtils.Lerp(ScorchConfig.PlateauMinLift, ScorchConfig.PlateauMaxLift,
            MathF.Pow(SplitMix64.Unit(cell.Hash, 2), 0.8f));
        var tilt = ScorchConfig.PlateauMaxTilt * SplitMix64.Unit(cell.Hash, 3);
        var (sin, cos) = MathF.SinCos(SplitMix64.Unit(cell.Hash, 4) * MathF.Tau);
        return lift + tilt * ((x - cell.X) * cos + (z - cell.Z) * sin);
    }

    // An upthrust ridge's lift: the crest on the noise's zero line, falling as (1 - n)^ScarpPower on one side and
    // (1 + n)^BackPower on the other, every RidgeToothBlocks square knocked down by its own share near the crest
    private static float Ridge(float x, float z, float wx, float wz)
    {
        var n = _ridge.GetNoise(wx, wz);
        var crest = n >= 0f ? MathF.Pow(1f - n, ScorchConfig.RidgeScarpPower) : MathF.Pow(1f + n, ScorchConfig.RidgeBackPower);
        var tooth = SplitMix64.Unit(SplitMix64.Hash((int)MathF.Floor(x / ScorchConfig.RidgeToothBlocks),
            (int)MathF.Floor(z / ScorchConfig.RidgeToothBlocks), WorldGenerationConfig.Seed ^ ToothSalt), 0);
        var height = ScorchConfig.RidgeHeight * (0.65f + 0.35f * _depth.GetNoise(x * 1.3f, z * 1.3f));
        return height * crest * (1f - ScorchConfig.RidgeToothDepth * tooth * crest * crest);
    }

    // An ash dune's lift: a gentle windward rise and a steep lee along the province's wind, warped into crescents
    private static float Dune(float x, float z)
    {
        var n = _dune.GetNoise(x, z);
        var along = (x * _duneCos + z * _duneSin) / ScorchConfig.DuneWavelength + ScorchConfig.DuneWarp * n;
        var s = along - MathF.Floor(along);
        var profile = s < 0.72f ? MathUtils.SmoothStep(0f, 0.72f, s) : 1f - MathUtils.SmoothStep(0.72f, 1f, s);
        return ScorchConfig.DuneHeight * profile * (0.6f + 0.4f * n);
    }

    // Whether a thin obsidian glass scar crosses the column, under its sparse mask
    private static bool Scar(float x, float z) =>
        _scarMask.GetNoise(x, z) > ScorchConfig.ScarMaskThreshold
        && MathF.Abs(_scar.GetNoise(x, z)) < ScorchConfig.ScarWidth;
}
