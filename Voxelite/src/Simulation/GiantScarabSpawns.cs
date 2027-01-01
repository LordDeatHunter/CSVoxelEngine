using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.Simulation;

/// <summary>
/// Where the giant scarab (<see cref="GiantScarab"/>) turns up beyond its surface rule
/// (<see cref="WildlifeSpawnRules.All"/>): on the dark floors of the desert's echo caves round a player underground
/// (<see cref="TryFindCaveFloor"/>), and on the sand at night only while few of them are about
/// (<see cref="SurfaceHasRoom"/>). It is hostile, so both wait for room under the hostile cap. GL-free.
/// </summary>
public static class GiantScarabSpawns
{
    // Dark floors of the desert's caves only, torch-safe like every hostile spawn, in the rats' ring
    private static readonly CaveSpawnSearch CaveSearch = new(
        WildlifeConfig.RatSpawnMinRadiusBlocks, WildlifeConfig.RatSpawnMaxRadiusBlocks, WildlifeConfig.RatSpawnTries,
        WildlifeConfig.RatSpawnSearchHalfHeight, WildlifeConfig.RatSpawnScanDepth, WildlifeConfig.RatSpawnMaxSkyLight,
        MobConfig.MobSpawnBlockLightLimit, CaveSpawnRules.Bit(CaveBiome.DesertEcho));

    /// <summary>Whether an underground wildlife turn whose roll is <paramref name="roll"/> (uniform in [0, 1)) is
    /// the scarabs' rather than the rats'.</summary>
    public static bool TakesCaveTurn(float roll) => roll < GiantScarabConfig.CaveSpawnChance;

    /// <summary>A dark floor of a desert cave round <paramref name="target"/> for one scarab; false when the tries
    /// found none (the caves here are not the desert's, or they are lit). <paramref name="biomes"/> names a floor's
    /// cave biome; null asks the world's own.</summary>
    public static bool TryFindCaveFloor(ChunkManager chunks, IMobTarget target, out int x, out int groundY, out int z,
        CaveBiomeResolver? biomes = null) =>
        MobSpawner.TryFindCaveSpawn(chunks, SpawnOrigin.Of(target), CaveSearch, biomes, out x, out groundY, out z, out _);

    /// <summary>Whether one more scarab may come out onto the sand at <paramref name="at"/>: fewer than
    /// <see cref="GiantScarabConfig.SurfaceMaxNearby"/> of them live within
    /// <see cref="GiantScarabConfig.SurfaceCrowdRadiusBlocks"/> among <paramref name="animals"/>.</summary>
    public static bool SurfaceHasRoom(IReadOnlyList<Animal> animals, Vector3 at)
    {
        var radiusSquared = GiantScarabConfig.SurfaceCrowdRadiusBlocks * GiantScarabConfig.SurfaceCrowdRadiusBlocks;
        var near = 0;
        foreach (var animal in animals)
        {
            if (animal.Kind != WildlifeKind.GiantScarab || animal.IsDying) continue;
            if (Vector3.DistanceSquared(animal.Position, at) <= radiusSquared) near++;
        }
        return near < GiantScarabConfig.SurfaceMaxNearby;
    }
}
