using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Desert;

namespace VoxelEngine.WorldGen;

/// <summary>Pure Dynamic desert field and the whole-column bare sand-sea verdict.</summary>
internal static class TerrainErg
{
    private static readonly GenerationalCache<(int X, int Z), bool> CoreCache =
        new(WorldGenerationConfig.ErgCoreCacheCapacity, WorldGenerationConfig.ErgCoreCacheGenerations);
    private static readonly Func<(int X, int Z), bool> BuildCoreFor = static key => BuildCore(key.X, key.Z);

    internal static void ResetCache()
    {
        CoreCache.Clear();
    }

    internal static float Weight(float x, float z, float desertWeight)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || desertWeight <= 0f) return 0f;
        return desertWeight * MathUtils.SmoothStep(WorldGenerationConfig.ErgStart,
            WorldGenerationConfig.ErgFull, TerrainNoise.ErgNoise.GetNoise(x, z));
    }

    /// <summary>The existing deterministic density roll's retained share outside the hard core.</summary>
    internal static float Retention(float x, float z)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 1f;
        BiomeClassifier.BiomeWeights(x, z, out _, out var desertWeight);
        return 1f - Weight(x, z, desertWeight);
    }

    // The wind coordinate rises gently for most of a wavelength and drops rapidly on its slip
    // face. Warped ridges keep the face aligned locally without a traversed-random site state.
    internal static float DuneDelta(float x, float z, float weight)
    {
        if (weight <= 0f) return 0f;
        var wind = x * 0.8f + z * 0.6f;
        var warp = TerrainNoise.ErgRidgeNoise.GetNoise(x, z) * WorldGenerationConfig.ErgRidgeWarp;
        var phase = (wind + warp) / WorldGenerationConfig.ErgDuneWavelength;
        phase -= MathF.Floor(phase);
        var crest = DesertZones.DuneProfile(phase, WorldGenerationConfig.ErgStossShare);
        return weight * TerrainRelief.DynamicSpawnClear(x, z)
            * WorldGenerationConfig.ErgDuneAmplitude * (crest - 0.5f);
    }

    /// <summary>Whether a whole chunk column is bare sand sea.</summary>
    internal static bool IsCore(int chunkX, int chunkZ)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        // The erg's own noise first: the desert weight only lowers it, and it says no nearly everywhere, for less than a
        // miss of the cache (the sites ask for chunk columns all over the map)
        var share = MathUtils.SmoothStep(WorldGenerationConfig.ErgStart, WorldGenerationConfig.ErgFull,
            TerrainNoise.ErgNoise.GetNoise((chunkX << Chunk.SizeShift) + Chunk.Size / 2, (chunkZ << Chunk.SizeShift) + Chunk.Size / 2));
        return share >= WorldGenerationConfig.ErgCoreThreshold && CoreCache.GetOrAdd((chunkX, chunkZ), BuildCoreFor);
    }

    /// <summary>Whether any complete core chunk column touches an inclusive footprint.</summary>
    internal static bool Intersects(int minX, int minZ, int maxX, int maxZ)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        for (var cx = minX >> Chunk.SizeShift; cx <= maxX >> Chunk.SizeShift; cx++)
        for (var cz = minZ >> Chunk.SizeShift; cz <= maxZ >> Chunk.SizeShift; cz++)
            if (IsCore(cx, cz)) return true;
        return false;
    }

    /// <summary>Whether a circular surface site reaches any cell of a complete core column.</summary>
    internal static bool IntersectsDisc(int x, int z, int radius)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        for (var cx = (x - radius) >> Chunk.SizeShift; cx <= (x + radius) >> Chunk.SizeShift; cx++)
        for (var cz = (z - radius) >> Chunk.SizeShift; cz <= (z + radius) >> Chunk.SizeShift; cz++)
        {
            if (!IsCore(cx, cz)) continue;
            var minX = (long)cx << Chunk.SizeShift;
            var minZ = (long)cz << Chunk.SizeShift;
            var dx = Math.Max(minX - x, Math.Max(0, (long)x - minX - Chunk.Size + 1));
            var dz = Math.Max(minZ - z, Math.Max(0, (long)z - minZ - Chunk.Size + 1));
            if (dx * dx + dz * dz <= (long)radius * radius) return true;
        }
        return false;
    }

    private static bool BuildCore(int chunkX, int chunkZ)
    {
        var x0 = chunkX << Chunk.SizeShift;
        var z0 = chunkZ << Chunk.SizeShift;
        BiomeClassifier.BiomeWeights(x0 + Chunk.Size / 2, z0 + Chunk.Size / 2,
            out _, out var desert);
        if (Weight(x0 + Chunk.Size / 2, z0 + Chunk.Size / 2, desert) < WorldGenerationConfig.ErgCoreThreshold)
            return false;
        for (var x = x0; x < x0 + Chunk.Size; x++)
        for (var z = z0; z < z0 + Chunk.Size; z++)
        {
            var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desertWeight);
            if (BiomeClassifier.DitherBiome(x, z, biome, ocean, desertWeight) != Biome.Desert)
                return false;
        }
        return true;
    }
}
