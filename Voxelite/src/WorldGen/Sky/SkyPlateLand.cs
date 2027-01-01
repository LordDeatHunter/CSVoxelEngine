using System;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The land of a Dynamic world's landmass plates (<see cref="SkyPlates"/>): a rounded, lumpy hull under a top that rolls in
/// broad hills and smaller knolls instead of stepping in even rings. A plateau's terraces come and go with a noise and
/// bend with the land, a peak is a broad shouldered hill. Stalactites hang in a few patches only. Never past the plate's
/// own <see cref="SkyPlate.Floor"/> and <see cref="SkyPlate.Ceiling"/>. A pure function of the column and the seed.
/// </summary>
internal static class SkyPlateLand
{
    private static FastNoiseLite _hills, _knolls, _lumps, _patches;

    static SkyPlateLand() => Reseed();

    /// <summary>Builds the noises from the current seed (static constructor and <see cref="SkyLandmasses.Reseed"/>).</summary>
    internal static void Reseed()
    {
        _hills = TerrainGenerator.MakeNoise(234, SkyIslandConfig.LandmassHillFrequency, octaves: 2);
        _knolls = TerrainGenerator.MakeNoise(235, SkyIslandConfig.LandKnollFrequency, octaves: 2);
        _lumps = TerrainGenerator.MakeNoise(236, SkyIslandConfig.HullLumpFrequency, octaves: 3);
        _patches = TerrainGenerator.MakeNoise(237, 1f / 130f);
    }

    /// <summary>The cells of <paramref name="plate"/> in a column <paramref name="edge"/> blocks in from its rim, read at
    /// (<paramref name="x"/>, <paramref name="z"/>) of the noises.</summary>
    internal static void Shape(in SkyPlate plate, float plateBlocks, float edge, float x, float z, out int bottom, out int top)
    {
        var knolls = Share(1.3f * _knolls.GetNoise(x, z));
        var patches = _patches.GetNoise(x, z);
        var hills = Share(1.25f * _hills.GetNoise(x, z));
        var relief = SkyIslandConfig.LandHillShare * hills * hills * (3f - 2f * hills) + (1f - SkyIslandConfig.LandHillShare) * knolls;
        var height = plate.Hills * relief;
        if (plate.Plateau)
        {
            // Benches in some places, open slopes in others; the knolls bend their edges off the contour lines
            var bend = height + 2f * knolls;
            var bench = MathF.Floor(bend / SkyIslandConfig.PlateTerraceStep) * SkyIslandConfig.PlateTerraceStep;
            height = MathUtils.Lerp(height, MathF.Min(plate.Hills, bench), MathUtils.SmoothStep(-0.25f, 0.2f, patches));
        }
        else if (plate.Peak > 0f)
        {
            var near = MathUtils.Clamp01(1f - plate.SiteDistance / (SkyIslandConfig.PlatePeakRadiusShare * 1.25f * plateBlocks));
            height = height * 0.5f + plate.Peak * MathUtils.SmoothStep(near) * (0.55f + 0.45f * knolls);
        }

        top = plate.BaseY + (int)(height * Shoulder(edge / SkyIslandConfig.LandShoulderBlocks) + 0.5f);

        var bowl = Shoulder(edge / (plateBlocks * SkyIslandConfig.HullRampShare));
        var lumps = 1f - SkyIslandConfig.HullLumpShare * Share(1.3f * _lumps.GetNoise(x, z));
        bottom = plate.BaseY - 1 - (int)(plate.Depth * bowl * lumps + Drip(x, z, patches) * bowl);
    }

    // A quarter circle: straight up at the rim, level where it is done
    private static float Shoulder(float t)
    {
        var left = 1f - MathUtils.Clamp01(t);
        return MathF.Sqrt(1f - left * left);
    }

    private static float Share(float noise) => MathUtils.Clamp01(0.5f + 0.5f * noise);

    private static float Drip(float x, float z, float patches)
    {
        if (patches < SkyIslandConfig.HullDripThreshold) return 0f;
        const float threshold = SkyIslandConfig.IslandStalactiteThreshold;
        return MathF.Max(0f, (SkyIslands.StalactiteNoise.GetNoise(x, z) - threshold) / (1f - threshold)) * SkyIslandConfig.IslandStalactiteMax;
    }
}
