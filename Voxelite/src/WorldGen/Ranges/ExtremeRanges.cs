using System;
using VoxelEngine.WorldGen.RiverCountry;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// Rare extreme mountain ranges (Dynamic worlds only): elongated chains of sheer, jagged summits that rise out of
/// the surrounding land within a short distance. <see cref="Profile"/> is the 0..1 share of the climb from the
/// land to the range's summit at a column: a low-frequency region noise decides where a range may stand, the zero
/// line of a warped spine noise is its crest line (a ridge, not a blob), and its cross section is a steep wall
/// (<see cref="ExtremeRangeConfig.WallWidth"/>) up to a shoulder, then a dome toward the crest line. Two ridged crest
/// fields carve the line into horns, saddles and valleys. <see cref="Apply"/> turns that into an absolute height,
/// climbing from the incoming land toward a summit that is high and snow-capped in humid or cold air and lower in
/// arid air (where the arid strata band the bare faces red and ochre), and terraces the faces into many-block steps.
/// The profile is exactly 0 in a Legacy world, in the relief spawn clearing, at or past the coast band, outside
/// the region and off the spine, so land there keeps its bits; it never reads a height, so no site recurses
/// through it. A pure function of position and the seed, safe on any thread.
/// </summary>
internal static class ExtremeRanges
{
    private static FastNoiseLite _regionNoise = null!;
    private static FastNoiseLite _spineNoise = null!;
    private static FastNoiseLite _spineWarp = null!;
    private static FastNoiseLite _crestNoise = null!;
    private static FastNoiseLite _cragNoise = null!;
    private static FastNoiseLite _summitNoise = null!;

    static ExtremeRanges() => Reseed();

    /// <summary>Builds the noise channels from the current seed; <see cref="WorldSeed.Apply"/> runs it between worlds.</summary>
    internal static void Reseed()
    {
        _regionNoise = TerrainNoise.MakeNoise(ExtremeRangeConfig.RegionSeedOffset, ExtremeRangeConfig.RegionFrequency);
        _spineNoise = TerrainNoise.MakeNoise(ExtremeRangeConfig.SpineSeedOffset, ExtremeRangeConfig.SpineFrequency);
        _spineWarp = TerrainNoise.MakeWarp(ExtremeRangeConfig.SpineWarpSeedOffset, ExtremeRangeConfig.SpineWarpFrequency,
            ExtremeRangeConfig.SpineWarpAmplitude, octaves: 2);
        _crestNoise = TerrainNoise.MakeNoise(ExtremeRangeConfig.CrestSeedOffset, ExtremeRangeConfig.CrestFrequency);
        _cragNoise = TerrainNoise.MakeNoise(ExtremeRangeConfig.CragSeedOffset, ExtremeRangeConfig.CragFrequency);
        _summitNoise = TerrainNoise.MakeNoise(ExtremeRangeConfig.SummitSeedOffset, ExtremeRangeConfig.SummitFrequency);
    }

    /// <summary>
    /// 0..1 share of the climb to the summit at (x, z), given the column's pre-island ocean weight (an island's
    /// fold never grows a range). Exactly 0 on a Legacy world, in the relief spawn clearing, at or past the coast
    /// band, outside the range region and off the spine; checked cheapest first, so most columns read one noise.
    /// </summary>
    internal static float Profile(float x, float z, float preOceanWeight)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        var coast = 1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.OceanShoreWeight, preOceanWeight);
        if (coast <= 0f) return 0f;
        var clear = TerrainRelief.SpawnClear(x, z);
        if (clear <= 0f) return 0f;
        var region = MathUtils.SmoothStep(ExtremeRangeConfig.RegionStart, ExtremeRangeConfig.RegionEnd,
            _regionNoise.GetNoise(x, z)) * ExtremeRangeConfig.Enabled;
        if (region <= 0f) return 0f;
        region *= JungleRivers.ReliefKept(x, z);
        if (region <= 0f) return 0f;

        var wx = x;
        var wz = z;
        _spineWarp.DomainWarp(ref wx, ref wz);
        var ridge = 1f - MathF.Abs(_spineNoise.GetNoise(wx, wz));
        // A steep wall at the foot, then a dome toward the crest line
        var wall = MathUtils.SmoothStep(ExtremeRangeConfig.SpineStart,
            ExtremeRangeConfig.SpineStart + ExtremeRangeConfig.WallWidth, ridge);
        if (wall <= 0f) return 0f;
        var dome = MathUtils.SmoothStep(ExtremeRangeConfig.SpineStart, 1f, ridge);

        // Summits and saddles: a broad ridged crest plus finer crags, read on the warped point so they follow
        // the winding line; the saddle floor keeps the chain joined between its horns
        var crest = MathF.Pow(1f - MathF.Abs(_crestNoise.GetNoise(wx, wz)), ExtremeRangeConfig.CrestSharpness);
        var crag = MathF.Pow(1f - MathF.Abs(_cragNoise.GetNoise(wx, wz)), ExtremeRangeConfig.CrestSharpness);
        var peaks = MathUtils.Lerp(crest, crag, ExtremeRangeConfig.CragShare);
        var height = ExtremeRangeConfig.SaddleFloor + (1f - ExtremeRangeConfig.SaddleFloor) * peaks;

        return wall * MathUtils.Lerp(ExtremeRangeConfig.ShoulderShare, 1f, dome) * height * region * clear * coast;
    }

    /// <summary>
    /// The absolute summit (x, z) climbs toward: <see cref="ExtremeRangeConfig.WetSummit"/> lowered toward
    /// <see cref="ExtremeRangeConfig.AridSummit"/> by the column's arid weight, minus the summit noise's share of
    /// <see cref="ExtremeRangeConfig.SummitVariation"/>.
    /// </summary>
    internal static float SummitAt(float x, float z, float aridWeight) =>
        MathUtils.Lerp(ExtremeRangeConfig.WetSummit, ExtremeRangeConfig.AridSummit, aridWeight)
        - ExtremeRangeConfig.SummitVariation * (0.5f + 0.5f * _summitNoise.GetNoise(x, z));

    /// <summary>
    /// <paramref name="land"/> raised by the range of <paramref name="profile"/>: a climb of that share from the
    /// land to <paramref name="summit"/>, its faces terraced into jittered steps that fade in from the foot. Never
    /// lowers the land and never passes the summit; returns <paramref name="land"/> itself where the profile is 0.
    /// </summary>
    internal static float Apply(float x, float z, float land, float profile, float summit)
    {
        if (profile <= 0f || summit <= land) return land;
        var raised = land + (summit - land) * profile;
        var jitter = ExtremeRangeConfig.StepJitter * _crestNoise.GetNoise(z, x);
        var stepped = MathUtils.Terrace(raised + jitter, ExtremeRangeConfig.StepHeight, ExtremeRangeConfig.StepRiserStart)
                      - jitter;
        var fade = MathUtils.SmoothStep(0f, ExtremeRangeConfig.StepFadeProfile, profile);
        var height = MathUtils.Lerp(raised, stepped, fade);
        return Math.Clamp(height, land, summit);
    }

    /// <summary>
    /// 0..1 share of the funky terrain (<see cref="Funky.FunkyTerrain"/>) a column keeps: none on a range's bare
    /// body, whose sheer faces would shred into floating lumps, easing back in across its grassy foot.
    /// </summary>
    internal static float FunkShare(float x, float z) =>
        1f - MathUtils.SmoothStep(0f, ExtremeRangeConfig.BareProfile,
            Profile(x, z, BiomeClassifier.PreIslandOceanWeight(x, z)));

    /// <summary>Whether a range column of <paramref name="profile"/> is bare rock: no soil, no trees.</summary>
    internal static bool IsBare(float profile) => profile >= ExtremeRangeConfig.BareProfile;

    /// <summary>
    /// Whether the bare column (x, z) lies in a range's foot band (<see cref="ExtremeRangeConfig.ScreeProfileStart"/>
    /// .. <see cref="ExtremeRangeConfig.ScreeProfileEnd"/>), where the gravel patches of the chunk fill's scree lie.
    /// The fill still asks for gentle ground, so a sheer step stays rock.
    /// </summary>
    internal static bool IsFootBand(float x, float z)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        var profile = Profile(x, z, BiomeClassifier.PreIslandOceanWeight(x, z));
        return profile >= ExtremeRangeConfig.ScreeProfileStart && profile <= ExtremeRangeConfig.ScreeProfileEnd;
    }
}
