using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Frost;

/// <summary>
/// The frozen wasteland's own land shape (Dynamic only), added to the forest profile of a Frozen column by
/// <see cref="TerrainGenerator"/> before the river valleys, so a river dries out as it climbs into the ranges. A zone
/// noise splits the biome into three sub-zones that blend smoothly: <b>rough plains</b> of frost-heaved hummocks (the
/// ground <see cref="FrostCracks"/> splits), <b>spiky ranges</b> of knife ridges and pointed horns from cubed ridged
/// noise, and <b>blocky massifs</b> of tall terraces with sheer risers, broken into chunky Voronoi blocks. Every term is
/// scaled by the frost weight (<see cref="BiomeClassifier.FrostOf"/>), so it is the exact identity off the frozen side of
/// the Frozen line and a border fades into its neighbor as a slope.
/// </summary>
internal static class FrostTerrain
{
    private const int BlockSalt = 0x46524F42; // "FROB"

    private static FastNoiseLite _zone = null!;
    private static FastNoiseLite _plain = null!;
    private static FastNoiseLite _heave = null!;
    private static FastNoiseLite _spike1 = null!;
    private static FastNoiseLite _spike2 = null!;
    private static FastNoiseLite _spike3 = null!;
    private static FastNoiseLite _spikeWarp = null!;
    private static FastNoiseLite _envelope = null!;
    private static FastNoiseLite _blocky = null!;

    static FrostTerrain() => Reseed();

    /// <summary>Rebuilds the noises from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        _zone = TerrainNoise.MakeNoise(881, FrostTerrainConfig.ZoneFrequency, octaves: 2);
        _plain = TerrainNoise.MakeNoise(882, FrostTerrainConfig.PlainFrequency, octaves: 2);
        _heave = TerrainNoise.MakeNoise(883, FrostTerrainConfig.HeaveFrequency);
        _spike1 = TerrainNoise.MakeNoise(884, FrostTerrainConfig.SpikeFrequency);
        _spike2 = TerrainNoise.MakeNoise(885, FrostTerrainConfig.SpikeFrequency * 2.3f);
        _spike3 = TerrainNoise.MakeNoise(886, FrostTerrainConfig.SpikeFrequency * 5.1f);
        _spikeWarp = TerrainNoise.MakeNoise(887, FrostTerrainConfig.SpikeWarpFrequency);
        _envelope = TerrainNoise.MakeNoise(888, FrostTerrainConfig.EnvelopeFrequency);
        _blocky = TerrainNoise.MakeNoise(889, FrostTerrainConfig.BlockyFrequency, octaves: 2);
        FrostCracks.Reseed();
    }

    /// <summary>The spiky-range and blocky-massif shares of (x, z), each 0..1 and never both above 0.</summary>
    internal static void Zones(float x, float z, out float spiky, out float blocky)
    {
        var n = _zone.GetNoise(x, z);
        spiky = MathUtils.SmoothStep(FrostTerrainConfig.ZoneStart, FrostTerrainConfig.ZoneEnd, n);
        blocky = MathUtils.SmoothStep(FrostTerrainConfig.ZoneStart, FrostTerrainConfig.ZoneEnd, -n);
    }

    /// <summary>
    /// <paramref name="height"/> reshaped by the frost relief at <paramref name="frost"/> weight: the exact input where
    /// the weight is 0. <paramref name="crackShare"/> is the rough plains' share (the weight times the share no
    /// mountain zone takes), which the cracks key on; <paramref name="bare"/> marks a spiky crest high enough to show
    /// bare rock.
    /// </summary>
    internal static float Apply(float x, float z, float height, float frost, out float crackShare, out bool bare)
    {
        crackShare = 0f;
        bare = false;
        if (frost <= 0f) return height;

        Zones(x, z, out var spiky, out var blocky);
        var mountain = MathF.Max(spiky, blocky);
        crackShare = frost * (1f - mountain);

        var plain = _plain.GetNoise(x, z) * FrostTerrainConfig.PlainAmplitude
                    + MathF.Max(0f, 1f - 4f * MathF.Abs(_heave.GetNoise(x, z))) * FrostTerrainConfig.HeaveAmplitude;
        var delta = plain * (1f - (1f - FrostTerrainConfig.PlainOnMountainShare) * mountain);

        if (spiky > 0f)
        {
            var spike = Spikes(x, z);
            delta += spiky * spike;
            bare = frost * spiky * spike >= FrostTerrainConfig.SpikeBareShare * FrostTerrainConfig.SpikeHeight;
        }
        if (blocky > 0f) delta += blocky * Massif(x, z);

        return TerrainPeaks.DynamicSoftCeiling(height + frost * delta);
    }

    // A spiky range's lift: a ridged octave (1 - |n|) squared into knife ridges, a finer one riding only on it so the
    // ridges break into horns where the two cross, and a faint third for the teeth, raised to SpikePower so the
    // summits come to points and the valleys between ranges stay low
    private static float Spikes(float x, float z)
    {
        var wx = x + _spikeWarp.GetNoise(x, z) * FrostTerrainConfig.SpikeWarpBlocks;
        var wz = z + _spikeWarp.GetNoise(z + 311f, x - 173f) * FrostTerrainConfig.SpikeWarpBlocks;
        var r1 = 1f - MathF.Abs(_spike1.GetNoise(wx, wz));
        var r2 = 1f - MathF.Abs(_spike2.GetNoise(wx, wz));
        var r3 = 1f - MathF.Abs(_spike3.GetNoise(x, z));
        var ridge = r1 * r1 * (0.62f + 0.38f * r2 * r2) + 0.1f * r1 * r1 * r3 * r3;
        var envelope = MathUtils.Lerp(FrostTerrainConfig.EnvelopeMin, 1f, 0.5f + 0.5f * _envelope.GetNoise(x, z));
        return FrostTerrainConfig.SpikeHeight * envelope * MathF.Pow(ridge / 1.1f, FrostTerrainConfig.SpikePower);
    }

    // A blocky massif's lift: a broad lump cut into BlockyStep terraces with sheer risers, and on the massif proper
    // (above its first step) each Voronoi block set 0..BlockMaxExtraSteps steps higher, so it breaks into chunky tiers
    private static float Massif(float x, float z)
    {
        var lump = MathUtils.SmoothStep(-0.25f, 0.65f, _blocky.GetNoise(x, z)) * FrostTerrainConfig.BlockyHeight;
        var stepped = MathUtils.Terrace(lump, FrostTerrainConfig.BlockyStep, FrostTerrainConfig.BlockyRiserStart);
        if (lump < FrostTerrainConfig.BlockyStep) return stepped;
        var cell = JitteredCells.Nearest(x, z, FrostTerrainConfig.BlockCellBlocks, BlockSalt,
            FrostTerrainConfig.BlockCellJitter).First;
        var extra = (int)(SplitMix64.Unit(cell.Hash, 2) * (FrostTerrainConfig.BlockMaxExtraSteps + 1));
        return stepped + extra * FrostTerrainConfig.BlockyStep;
    }
}
