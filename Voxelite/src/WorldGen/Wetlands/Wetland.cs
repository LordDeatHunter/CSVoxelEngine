using System;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Wetlands;

/// <summary>
/// The Dynamic wetlands: the swamp (<see cref="Biome.Swamp"/>, temperate or warm wet lowland) and the mangrove swamp
/// (<see cref="Biome.Mangrove"/>, warm wet coast). One low-frequency province noise picks where they lie; the swamp
/// weight is min(province, wet, not cold) and the mangrove weight min(province, wet, warm, coast), both scaled by the
/// land share, the lowland (no highland, cordillera or tableland), the coast that is not a sea cliff coast and the Dynamic spawn clearing, so both are exactly 0 in a Legacy world, at the origin and off their
/// climate. Where a weight is above 0 the land is pulled onto a sea-level profile of hummocks and pools at most
/// <see cref="WetlandConfig.MaxPoolDepth"/> deep (<see cref="Shape"/>), and the column's water stands at the sea level
/// (<see cref="WaterBodies.WaterLevelFor"/>), so every pool the profile digs is flooded, at the level every river and
/// the sea share. A pure, thread-safe function of (x, z) and the seed.
/// </summary>
internal static class Wetland
{
    private static FastNoiseLite ProvinceNoise = null!;
    private static FastNoiseLite HummockNoise = null!;
    private static FastNoiseLite GroundNoise = null!;

    static Wetland() => Reseed();

    /// <summary>Builds the noises from the current seed: once from the static constructor, and again by
    /// <see cref="WorldSeed.Apply"/> while no worker thread runs.</summary>
    internal static void Reseed()
    {
        ProvinceNoise = TerrainNoise.MakeNoise(WetlandConfig.ProvinceSeedOffset, WetlandConfig.ProvinceFrequency);
        HummockNoise = TerrainNoise.MakeNoise(WetlandConfig.HummockSeedOffset, WetlandConfig.HummockFrequency, octaves: 2);
        GroundNoise = TerrainNoise.MakeNoise(WetlandConfig.GroundSeedOffset, WetlandConfig.GroundFrequency);
    }

    /// <summary>Whether a biome is one of the wetlands.</summary>
    public static bool IsWetland(Biome biome) => biome is Biome.Swamp or Biome.Mangrove;

    /// <summary>
    /// The swamp and mangrove weights of (x, z) from its climate sample (raw <paramref name="temperature"/> and
    /// <paramref name="humidity"/>, <see cref="BiomeClassifier.SampleClimate"/>) and its folded ocean weight. Each is
    /// a min of ramps that is exactly 0.5 on its classification line, times the land share and the Dynamic spawn
    /// clearing; both are exactly 0 outside the Dynamic profile.
    /// </summary>
    internal static void Weights(float x, float z, float temperature, float humidity, float oceanWeight,
        out float swamp, out float mangrove)
    {
        swamp = 0f;
        mangrove = 0f;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;
        var clear = TerrainRelief.DynamicSpawnClear(x, z);
        if (clear <= 0f) return;
        var wet = 1f - BiomeClassifier.SemiDryOf(humidity);
        if (wet <= 0f) return;

        var province = ProvinceNoise.GetNoise(x, z);
        var swampProvince = MathUtils.SmoothStep(WetlandConfig.SwampProvinceStart, WetlandConfig.SwampProvinceEnd, province);
        var notCold = 1f - MathUtils.SmoothStep(WetlandConfig.ColdFadeStart, WetlandConfig.ColdFadeEnd,
            BiomeClassifier.ColdOf(temperature));
        var swampClimate = MathF.Min(MathF.Min(swampProvince, wet), notCold);
        var coast = MathUtils.SmoothStep(WetlandConfig.MangroveCoastStart, WetlandConfig.MangroveCoastEnd, oceanWeight);
        var mangroveProvince = MathUtils.SmoothStep(WetlandConfig.MangroveProvinceStart,
            WetlandConfig.MangroveProvinceEnd, province);
        var mangroveClimate = MathF.Min(MathF.Min(mangroveProvince, wet), MathF.Min(BiomeClassifier.WarmOf(temperature), coast));
        // Most land has the climate of neither, which costs far less to see than the relief below
        if (swampClimate <= 0f && mangroveClimate <= 0f) return;

        // A marsh is lowland: the relief's highlands, cordilleras and tablelands (pure noise masks, never a height read)
        // fade it out
        var highland = TerrainRelief.HighlandWeight(x, z);
        var cordillera = TerrainRelief.CordilleraSupport(x, z);
        var upland = MathF.Max(MathF.Max(highland, cordillera),
            TerrainShelves.TablelandMask(x, z, highland, cordillera, oceanWeight, out _));
        var lowland = 1f - MathUtils.SmoothStep(WetlandConfig.UplandStart, WetlandConfig.UplandEnd, upland);
        if (lowland <= 0f) return;
        // A sea cliff coast (SeaCliffs) owns its shore: its sunk sea floor and its plateau are never pulled onto the marsh
        var land = (1f - oceanWeight) * clear * lowland * (1f - SeaCliffs.Region(x, z, oceanWeight));
        swamp = swampClimate * land;
        mangrove = mangroveClimate * land;
    }

    /// <summary>
    /// Pulls <paramref name="height"/> onto the wetland profile: each weight's share (<see cref="ShapeShare"/>) lerps it
    /// toward its own sea-level hummock profile (<see cref="ProfileHeight"/>), faded out as the land climbs from
    /// <see cref="WetlandConfig.LowlandStart"/> to <see cref="WetlandConfig.LowlandEnd"/>. The exact identity where
    /// both weights are 0, so every other column keeps its bits. The profile never lies deeper than
    /// <see cref="WetlandConfig.MaxPoolDepth"/> under the sea and the land it replaces is at least at the sea level
    /// (the shore clamp), so the result never does either.
    /// </summary>
    internal static float Shape(float x, float z, float height, float swamp, float mangrove)
    {
        if (swamp <= 0f && mangrove <= 0f) return height;
        var lowland = 1f - MathUtils.SmoothStep(WetlandConfig.LowlandStart, WetlandConfig.LowlandEnd, height);
        if (lowland <= 0f) return height;
        var hummock = HummockNoise.GetNoise(x, z);
        var swampShare = ShapeShare(swamp);
        if (swampShare > 0f)
            height = MathUtils.Lerp(height, ProfileHeight(hummock, WetlandConfig.SwampLevelBias,
                WetlandConfig.SwampHummockAmplitude), swampShare * lowland);
        var mangroveShare = ShapeShare(mangrove);
        if (mangroveShare > 0f)
            height = MathUtils.Lerp(height, ProfileHeight(hummock, WetlandConfig.MangroveLevelBias,
                WetlandConfig.MangroveHummockAmplitude), mangroveShare * lowland);
        return height;
    }

    /// <summary>How much of the profile a wetland weight lays: 0 up to <see cref="WetlandConfig.ShapeStart"/>, all of
    /// it from <see cref="WetlandConfig.ShapeEnd"/>, so the biome (weight 0.5 and up) is mostly marsh and its fringe
    /// a slope down to it.</summary>
    internal static float ShapeShare(float weight) =>
        MathUtils.SmoothStep(WetlandConfig.ShapeStart, WetlandConfig.ShapeEnd, weight);

    /// <summary>The sea-level profile for a hummock noise sample: the sea level plus the bias and the scaled noise,
    /// never deeper than <see cref="WetlandConfig.MaxPoolDepth"/> under the sea level.</summary>
    internal static float ProfileHeight(float hummock, float bias, float amplitude) =>
        MathF.Max(WorldGenerationConfig.SeaLevel + bias + hummock * amplitude,
            WorldGenerationConfig.SeaLevel - WetlandConfig.MaxPoolDepth);

    /// <summary>
    /// The surface block of a dry wetland column whose fill would wear <paramref name="topBlock"/>: a mangrove's
    /// ground is all mud, a swamp's mud in noise patches and grass elsewhere. Any other biome, and a top that is not
    /// the grass surface (a beach, a bare rock column), keeps <paramref name="topBlock"/>.
    /// </summary>
    public static ushort SurfaceBlock(Biome biome, int x, int z, ushort topBlock)
    {
        if (!IsWetland(biome) || topBlock != TerrainGenerator.SurfaceBlock && topBlock != TerrainGenerator.SandBlock
            && topBlock != TerrainGenerator.GravelBlock)
            return topBlock;
        if (biome == Biome.Mangrove) return TerrainGenerator.MudBlock;
        // A swamp's lake or river rim wears mud, not a beach
        if (topBlock != TerrainGenerator.SurfaceBlock) return TerrainGenerator.MudBlock;
        return GroundNoise.GetNoise(x, z) > WetlandConfig.SwampMudThreshold ? TerrainGenerator.MudBlock : topBlock;
    }
}
